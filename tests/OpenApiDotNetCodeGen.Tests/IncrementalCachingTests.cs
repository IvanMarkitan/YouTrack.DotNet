using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using OpenApiDotNetCodeGen.SourceGenerator;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Drives the generator through two builds with step tracking on. The pipeline carries strings and
/// flattens a document's answer into one item per file, so an unchanged rebuild reuses every file
/// and an edit to one model re-adds that model's file and nothing else.
/// </summary>
public sealed class IncrementalCachingTests
{
    [Fact]
    public void Pipeline_AnUnchangedRebuildReusesEveryFile()
    {
        GeneratorDriver driver = Create(new Document("pets.openapi.json", Plain));
        var compilation = Compilation();

        driver = driver.RunGenerators(compilation);
        var first = Entries(driver);
        Assert.NotEmpty(first);

        driver = driver.RunGenerators(compilation);
        var second = Entries(driver);

        Assert.Equal(first.Select(static item => item.Entry), second.Select(static item => item.Entry));
        Assert.All(
            second,
            static item => Assert.Equal(IncrementalStepRunReason.Cached, item.Output));
    }

    [Fact]
    public void Pipeline_AChangedPropertyReEmitsOnlyItsOwnFile()
    {
        var original = new Document("pets.openapi.json", Plain);
        GeneratorDriver driver = Create(original);
        driver = driver.RunGenerators(Compilation());
        var before = Entries(driver);
        Assert.Contains(before, static item => Hint(item.Entry) == "pets/Models/Pet/Pet.cs");

        driver = driver.ReplaceAdditionalText(
            original,
            new Document("pets.openapi.json", Documented));
        driver = driver.RunGenerators(Compilation());
        var after = Entries(driver);

        Assert.Equal(
            before.Select(static item => Hint(item.Entry)),
            after.Select(static item => Hint(item.Entry)));
        Assert.Equal(
            ["pets/Models/Pet/Pet.cs"],
            after
                .Where(static item => item.Output is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New)
                .Select(static item => Hint(item.Entry)));
    }

    /// <summary>The hint of a file entry, or an empty key for a finding, which no step orders by name.</summary>
    private static string Hint(GenerationEntry entry) =>
        entry is GenerationEntry.Source source ? source.File.HintName : string.Empty;

    private static GeneratorDriver Create(params AdditionalText[] documents) =>
        CSharpGeneratorDriver.Create(
            generators: [new OpenApiSourceGenerator().AsSourceGenerator()],
            additionalTexts: documents,
            driverOptions: new GeneratorDriverOptions(
                IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps: true));

    private static CSharpCompilation Compilation() =>
        CSharpCompilation.Create(
            "Consumer",
            [CSharpSyntaxTree.ParseText("namespace Consumer; public sealed class Anchor { }")],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private static List<(GenerationEntry Entry, IncrementalStepRunReason Output)> Entries(
        GeneratorDriver driver)
    {
        var result = driver.GetRunResult().Results[0];
        var entries = new List<(GenerationEntry Entry, IncrementalStepRunReason Output)>();

        foreach (var step in result.TrackedOutputSteps.SelectMany(static pair => pair.Value))
        {
            var link = Assert.Single(step.Inputs);
            entries.Add((
                Assert.IsAssignableFrom<GenerationEntry>(link.Source.Outputs[link.OutputIndex].Value),
                Assert.Single(step.Outputs).Reason));
        }

        return entries
            .OrderBy(static item => Hint(item.Entry), StringComparer.Ordinal)
            .ToList();
    }

    private sealed class Document(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) =>
            SourceText.From(text);
    }

    private const string Plain =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Pets", "version": "1.0.0" },
          "servers": [ { "url": "https://pets.example.com/api" } ],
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

    private const string Documented =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Pets", "version": "1.0.0" },
          "servers": [ { "url": "https://pets.example.com/api" } ],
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
                  "name": { "type": "string", "description": "The pet's name." }
                }
              }
            }
          }
        }
        """;
}