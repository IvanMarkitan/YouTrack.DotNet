using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards that a keyword constraining a value reaches the member it constrains — as the data
/// annotation that states it, or as a remark where no annotation exists — and that the same run's
/// exported schema keeps every keyword the document spelled.
/// </summary>
public sealed class ConstraintTests
{
    [Fact]
    public void Generate_AConstrainedSchema_CarriesEachKeywordAsAnAttributeOrARemark()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Constrained);

            Assert.True(result.Succeeded);
            var widget = One(result, Path.Combine("Models", "Widget", "Widget.cs")).Text;

            // Every attribute line the class carries, in member order: a constraint that landed in
            // a remark instead of on the member would be missing from this list.
            Assert.Equal(
                [
                    "[DataType(DataType.DateTime)]",
                    "[JsonPropertyName(\"at\")]",
                    "[StringLength(12, MinimumLength = 3)]",
                    "[JsonPropertyName(\"code\")]",
                    "[JsonPropertyName(\"handle\")]",
                    "[MinLength(1)]",
                    "[MaxLength(8)]",
                    "[JsonPropertyName(\"labels\")]",
                    "[JsonPropertyName(\"meta\")]",
                    "[StringLength(40, MinimumLength = 2)]",
                    "[RegularExpression(\"^[a-z][a-z0-9-]*$\")]",
                    "[JsonPropertyName(\"name\")]",
                    "[JsonPropertyName(\"note\")]",
                    "[JsonPropertyName(\"ratio\")]",
                    "[Range(typeof(int), \"1\", \"5\")]",
                    "[JsonPropertyName(\"score\")]",
                    "[DataType(DataType.Url)]",
                    "[JsonPropertyName(\"site\")]",
                    "[JsonPropertyName(\"slug\")]",
                ],
                AttributeLines(widget));
            Assert.Contains("using System.ComponentModel.DataAnnotations;", widget, StringComparison.Ordinal);

            // The count and the typed bound are reflection-dependent for trimming, so a file that
            // carries one keeps the consumer's trimmed build quiet about its own metadata.
            Assert.Contains("#pragma warning disable IL2026", widget, StringComparison.Ordinal);

            // What no annotation states is a remark, so the keyword still reaches the caller.
            Assert.Contains("A multiple of 1.", widget, StringComparison.Ordinal);
            Assert.Contains("The value is greater than 0.", widget, StringComparison.Ordinal);
            Assert.Contains("Items are unique.", widget, StringComparison.Ordinal);
            Assert.Contains("Format: uuid.", widget, StringComparison.Ordinal);
            Assert.Contains("The value must not match", widget, StringComparison.Ordinal);
            Assert.Contains("At least 1 properties.", widget, StringComparison.Ordinal);
            Assert.Contains("At most 4 properties.", widget, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_TheSameDocument_ExportedSchemaKeepsEveryKeyword()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Constrained);

            Assert.True(result.Succeeded);
            Assert.NotNull(result.JsonSchemaDirectory);
            var properties = Schema(result.JsonSchemaDirectory!, "Widget")["properties"]!.AsObject();

            Assert.Equal(2, properties["name"]!["minLength"]!.GetValue<int>());
            Assert.Equal(40, properties["name"]!["maxLength"]!.GetValue<int>());
            Assert.Equal("^[a-z][a-z0-9-]*$", properties["name"]!["pattern"]!.GetValue<string>());
            Assert.Equal(1, properties["score"]!["minimum"]!.GetValue<int>());
            Assert.Equal(5, properties["score"]!["maximum"]!.GetValue<int>());
            Assert.Equal(1, properties["score"]!["multipleOf"]!.GetValue<int>());
            Assert.Equal(8, properties["labels"]!["maxItems"]!.GetValue<int>());
            Assert.Equal(1, properties["labels"]!["minItems"]!.GetValue<int>());
            Assert.True(properties["labels"]!["uniqueItems"]!.GetValue<bool>());
            Assert.Equal("date-time", properties["at"]!["format"]!.GetValue<string>());
            Assert.NotNull(properties["slug"]!["not"]);

            // A boolean exclusiveMinimum is rewritten to the number it excludes and keeps nothing
            // else, so the export says the same thing the remark on the member says.
            Assert.Equal(0, properties["ratio"]!["exclusiveMinimum"]!.GetValue<int>());
            Assert.Null(properties["ratio"]!["minimum"]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_A31NumericExclusiveBound_IsRemarkedAsTheGreaterOrLesserValue()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, NumericExclusive);

            Assert.True(result.Succeeded);
            var widget = One(result, Path.Combine("Models", "Widget", "Widget.cs")).Text;

            // The range attribute compares inclusively, so a bound the document excludes is stated
            // in words rather than widened into an attribute that accepts the excluded value.
            Assert.Contains("The value is greater than 0.5.", widget, StringComparison.Ordinal);
            Assert.Contains("The value is less than 10.", widget, StringComparison.Ordinal);
            Assert.DoesNotContain("[Range(", widget, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Runs the generator over a document written into <paramref name="root"/>, exporting the schema
    /// tree beside the client so one run proves both halves of the row.
    /// </summary>
    private static GenerationResult Run(string root, string document)
    {
        var specPath = Path.Combine(root, "widgets.openapi.json");
        File.WriteAllText(specPath, document);
        return CodeGenerator.Generate(new GenerationOptions
        {
            SpecPath = specPath,
            SdkDirectory = Path.Combine(root, "sdk"),
            ContractsDirectory = Path.Combine(root, "contracts"),
            JsonSchemaDirectory = Path.Combine(root, "Schemas"),
        });
    }

    /// <summary>The attribute lines a generated file carries, trimmed and in file order.</summary>
    private static IReadOnlyList<string> AttributeLines(string text) =>
        text
            .Split('\n')
            .Select(static line => line.Trim())
            .Where(static line => line.StartsWith('[') && line.EndsWith(']'))
            .ToList();

    private static GeneratedSource One(GenerationResult result, string suffix) =>
        Assert.Single(
            result.Files,
            file => file.Path.EndsWith(suffix, StringComparison.Ordinal));

    private static JsonObject Schema(string directory, string name) =>
        JsonNode.Parse(File.ReadAllText(
            Path.Combine(directory, name, name + ".schema.json")))!.AsObject();

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "openaidotnetcodegen-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private const string Constrained =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Widgets", "version": "1.0.0" },
          "servers": [ { "url": "https://widgets.example.test/api" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Widget": {
                "type": "object",
                "required": [ "name" ],
                "properties": {
                  "name": {
                    "type": "string",
                    "minLength": 2,
                    "maxLength": 40,
                    "pattern": "^[a-z][a-z0-9-]*$"
                  },
                  "score": {
                    "type": "integer",
                    "minimum": 1,
                    "maximum": 5,
                    "multipleOf": 1
                  },
                  "ratio": {
                    "type": "number",
                    "minimum": 0,
                    "exclusiveMinimum": true
                  },
                  "labels": {
                    "type": "array",
                    "minItems": 1,
                    "maxItems": 8,
                    "uniqueItems": true,
                    "items": { "type": "string" }
                  },
                  "at": { "type": "string", "format": "date-time" },
                  "site": { "type": "string", "format": "uri" },
                  "handle": { "type": "string", "format": "uuid" },
                  "slug": { "type": "string", "not": { "pattern": "^admin$" } },
                  "code": { "$ref": "#/components/schemas/Code" },
                  "meta": { "$ref": "#/components/schemas/Meta" },
                  "note": { "type": "string" }
                }
              },
              "Code": { "type": "string", "minLength": 3, "maxLength": 12 },
              "Meta": {
                "type": "object",
                "minProperties": 1,
                "maxProperties": 4,
                "properties": { "note": { "type": "string" } }
              }
            }
          }
        }
        """;

    private const string NumericExclusive =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Widgets", "version": "1.0.0" },
          "servers": [ { "url": "https://widgets.example.test/api" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Widget": {
                "type": "object",
                "required": [ "ratio", "count" ],
                "properties": {
                  "ratio": { "type": "number", "exclusiveMinimum": 0.5 },
                  "count": { "type": "integer", "exclusiveMaximum": 10 }
                }
              }
            }
          }
        }
        """;
}