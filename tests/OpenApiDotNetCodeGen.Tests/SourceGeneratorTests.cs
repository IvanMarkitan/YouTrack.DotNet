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
                "petstore/Transport/PetstoreBearerTokenHandler.cs",
            ],
            result.GeneratedSources.Select(static source => source.HintName));

        Assert.DoesNotContain(
            result.Diagnostics,
            static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);

        // A generator cannot see another generator's output, so the tree it places carries no
        // context and resolves metadata through the options instead of naming one.
        Assert.DoesNotContain(
            result.GeneratedSources,
            static source => source.HintName.Contains("JsonContext", StringComparison.Ordinal));
        Assert.Contains(
            "(JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));",
            Text(result, "petstore/PetstoreJson.cs"));
        Assert.Contains(
            "namespace Petstore.Contracts;",
            Text(result, "petstore/Models/Pet/Pet.cs"));
        Assert.Contains(
            "namespace Petstore;",
            Text(result, "petstore/Features/Pets/PetsClient.cs"));
    }

    [Fact]
    public void Generate_TheEmittedTreeCompiles()
    {
        var result = Run(("petstore.openapi.json", PetStore));

        Assert.Empty(GeneratorHarness.Compile(result));
    }

    [Fact]
    public void Generate_EmitsTheResponseHeadersRecordAndTheTreeCompiles()
    {
        var result = Run(("petstore.openapi.json", PetStoreWithHeaders));

        var hint = Assert.Single(
            result.GeneratedSources.Select(static source => source.HintName),
            static name => name.EndsWith("GetPetsResponseHeaders.cs", StringComparison.Ordinal));
        Assert.StartsWith("petstore/Models/Responses/", hint, StringComparison.Ordinal);

        // The declared header and the one a $ref names each get a member typed by its schema.
        var headers = Text(result, hint);
        Assert.Contains("public required int XTotalCount { get; init; }", headers);
        Assert.Contains("public long? XRateLimit { get; init; }", headers);
        Assert.Contains("using System.Globalization;", headers);

        Assert.Empty(GeneratorHarness.Compile(result));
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
            new GeneratorHarness.Options(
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
            new GeneratorHarness.Options(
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
        Assert.Empty(GeneratorHarness.Compile(result));
    }

    private static string Text(GeneratorRunResult result, string hintName) =>
        GeneratorHarness.Text(result, hintName);

    private static GeneratorRunResult Run(
        params (string Path, string Text)[] documents) =>
        GeneratorHarness.Run(documents);

    private static GeneratorRunResult Run(
        (string Path, string Text)[] documents,
        AnalyzerConfigOptionsProvider options) =>
        GeneratorHarness.Run(documents, options);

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

    private const string PetStoreWithHeaders =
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
                    "headers": {
                      "X-Total-Count": { "required": true, "schema": { "type": "integer" } },
                      "X-Rate-Limit": { "$ref": "#/components/headers/RateLimit" }
                    },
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
            },
            "headers": {
              "RateLimit": {
                "description": "Requests left in the window.",
                "schema": { "type": "integer", "format": "int64" }
              }
            }
          }
        }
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