using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using OpenApiDotNetCodeGen.SourceGenerator;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the incremental generator the way a build does: a compilation declares the document as an
/// additional file, the generator runs, and the sources it answers are the client the build compiles.
/// </summary>
public sealed class SourceGeneratorTests
{
    [Fact]
    public void Generate_EmitsAClientFromAnAdditionalFile()
    {
        var result = Run(("petstore.openapi.json", PetStore));

        Assert.Equal(
            [
                "petstore/Features/Pets/PetsApi.cs",
                "petstore/Features/Pets/PetsClient.cs",
                "petstore/Features/Pets/PetsEndpoints.cs",
                "petstore/Features/Shared/ApiEndpoints.cs",
                "petstore/Features/Shared/IPetstoreApi.cs",
                "petstore/Models/Pet/Pet.cs",
                "petstore/PetstoreClient.cs",
                "petstore/PetstoreJson.cs",
                "petstore/Transport/ApiError.cs",
                "petstore/Transport/ApiResponse.cs",
            ],
            result.GeneratedSources.Select(static source => source.HintName));

        Assert.DoesNotContain(
            result.Diagnostics,
            static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains(
            "namespace Petstore.Contracts;",
            Text(result, "petstore/Models/Pet/Pet.cs"));
        Assert.Contains(
            "namespace Petstore;",
            Text(result, "petstore/Features/Pets/PetsClient.cs"));
    }

    [Fact]
    public void Generate_IgnoresAFileThatIsNotAnOpenApiDocument()
    {
        var result = Run(("notes.json", PetStore));

        Assert.Empty(result.GeneratedSources);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Generate_ReadsYamlAsWellAsJson()
    {
        var result = Run(("petstore.openapi.yaml", PetStoreYaml));

        Assert.Contains(
            "petstore/Models/Pet/Pet.cs",
            result.GeneratedSources.Select(static source => source.HintName));
    }

    [Fact]
    public void Generate_ReportsOneDiagnosticForADocumentItCannotRead()
    {
        var result = Run(("broken.openapi.json", "{ this is not a document"));

        Assert.Empty(result.GeneratedSources);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("OPENAPI001", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("broken.openapi.json", diagnostic.GetMessage());
    }

    [Fact]
    public void Generate_ReportsEachLintErrorAtTheDocument()
    {
        var result = Run(("broken.openapi.json", """{ "info": { "title": "Pets", "version": "1.0.0" } }"""));

        Assert.Empty(result.GeneratedSources);
        var diagnostic = Assert.Single(
            result.Diagnostics,
            static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Equal("OPENAPIVersionMissing", diagnostic.Id);
        Assert.Equal(
            "missing 'openapi' version; expected OpenAPI 3.0.x, 3.1.x or 3.2.x",
            diagnostic.GetMessage());
        Assert.Equal("broken.openapi.json", diagnostic.Location.GetLineSpan().Path);
        Assert.All(
            result.Diagnostics,
            static diagnostic => Assert.Equal("broken.openapi.json", diagnostic.Location.GetLineSpan().Path));
    }

    [Fact]
    public void Generate_ReportsAWarningAndStillEmitsTheClient()
    {
        var result = Run(("petstore.openapi.json", WithoutInfoVersion));

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("OPENAPIInfoVersionMissing", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains(
            "petstore/Models/Pet/Pet.cs",
            result.GeneratedSources.Select(static source => source.HintName));
    }

    [Fact]
    public void Generate_BuildPropertiesShapeTheEmittedTree()
    {
        var result = Run(
            [("petstore.openapi.json", PetStore)],
            new Options(
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["build_property.OpenApiNamespace"] = "Acme",
                    ["build_property.OpenApiClientName"] = "PetstoreGateway",
                    ["build_property.OpenApiModelDomains"] = "flat",
                }));

        var hints = result.GeneratedSources.Select(static source => source.HintName).ToList();
        Assert.Contains("petstore/PetstoreGateway.cs", hints);
        Assert.Contains("petstore/Models/Shared/Pet.cs", hints);
        Assert.Contains("namespace Acme;", Text(result, "petstore/PetstoreGateway.cs"));
        Assert.Contains("namespace Acme.Contracts;", Text(result, "petstore/Models/Shared/Pet.cs"));
    }

    [Fact]
    public void Generate_AnAdditionalFilesMetadataWinsOverTheBuildProperty()
    {
        var result = Run(
            [("petstore.openapi.json", PetStore)],
            new Options(
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["build_property.OpenApiNamespace"] = "FromProperty",
                },
                new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
                {
                    ["petstore.openapi.json"] = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["build_metadata.AdditionalFiles.OpenApiNamespace"] = "PerDocument",
                    },
                }));

        Assert.Contains("namespace PerDocument;", Text(result, "petstore/Features/Pets/PetsClient.cs"));
    }

    [Fact]
    public void Generate_FilesTwoDocumentsUnderTheirOwnFolders()
    {
        var result = Run(
            ("petstore.openapi.json", PetStore),
            ("notes.openapi.json", PetStore.Replace("\"Petstore\"", "\"Notes\"", StringComparison.Ordinal)));

        var hints = result.GeneratedSources.Select(static source => source.HintName).ToList();

        Assert.Equal(hints.Count, hints.Distinct(StringComparer.Ordinal).Count());
        Assert.All(
            hints,
            hint => Assert.True(
                hint.StartsWith("petstore/", StringComparison.Ordinal) ||
                hint.StartsWith("notes/", StringComparison.Ordinal),
                hint));
    }

    private static string Text(GeneratorRunResult result, string hintName) =>
        result.GeneratedSources
            .Single(source => source.HintName == hintName)
            .SourceText
            .ToString();

    private static GeneratorRunResult Run(
        params (string Path, string Text)[] documents) =>
        Run(documents, new Options(new Dictionary<string, string>()));

    private static GeneratorRunResult Run(
        (string Path, string Text)[] documents,
        AnalyzerConfigOptionsProvider options)
    {
        var compilation = CSharpCompilation.Create(
            "Consumer",
            [CSharpSyntaxTree.ParseText("namespace Consumer; public sealed class Anchor { }")],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = CSharpGeneratorDriver.Create(
            generators: [new OpenApiSourceGenerator().AsSourceGenerator()],
            additionalTexts: documents.Select(document => new Document(document.Path, document.Text)),
            optionsProvider: options);

        return driver
            .RunGenerators(compilation)
            .GetRunResult()
            .Results[0];
    }

    private sealed class Document(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) =>
            SourceText.From(text);
    }

    /// <summary>The build properties and per-file metadata a compilation hands a generator.</summary>
    private sealed class Options(
        IReadOnlyDictionary<string, string> properties,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? metadata = null)
        : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(properties);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values(new Dictionary<string, string>());

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) =>
            new Values(
                metadata is not null && metadata.TryGetValue(textFile.Path, out var values)
                    ? values
                    : new Dictionary<string, string>());

        private sealed class Values(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }

    private const string WithoutInfoVersion =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Petstore" },
          "servers": [ { "url": "https://petstore.example.com/api" } ],
          "paths": {
            "/pets": {
              "get": {
                "tags": [ "Pets" ],
                "summary": "List pets",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Pet" } }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Pet": {
                "type": "object",
                "required": [ "id" ],
                "properties": {
                  "id": { "type": "string" },
                  "name": { "type": "string" }
                }
              }
            }
          }
        }
        """;

    private const string PetStoreYaml =
        """
        openapi: "3.0.3"
        info:
          title: Petstore
          version: "1.0.0"
        servers:
          - url: https://petstore.example.com/api
        paths:
          /pets:
            get:
              tags: [ Pets ]
              summary: List pets
              responses:
                "200":
                  description: ok
                  content:
                    application/json:
                      schema:
                        type: array
                        items:
                          $ref: "#/components/schemas/Pet"
        components:
          schemas:
            Pet:
              type: object
              required: [ id ]
              properties:
                id: { type: string }
                name: { type: string }
        """;

    private const string PetStore =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Petstore", "version": "1.0.0" },
          "servers": [ { "url": "https://petstore.example.com/api" } ],
          "paths": {
            "/pets": {
              "get": {
                "tags": [ "Pets" ],
                "summary": "List pets",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Pet" } }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Pet": {
                "type": "object",
                "required": [ "id" ],
                "properties": {
                  "id": { "type": "string" },
                  "name": { "type": "string" }
                }
              }
            }
          }
        }
        """;
}