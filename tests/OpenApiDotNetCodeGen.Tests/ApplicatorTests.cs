namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the key and cardinality applicators: a closed object is not typed as a map that would
/// admit the keys it refuses, a map states the rule its keys obey, and an array states how many of
/// its elements the <c>contains</c> schema demands.
/// </summary>
public sealed class ApplicatorTests
{
    [Fact]
    public void Generate_AClosedObjectAndACountedArray_StatesEachRuleOnItsMember()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Applicators);
            Assert.True(result.Succeeded);

            var widget = File.ReadAllText(Model(root, "Widget"));

            // `unevaluatedProperties: false` refuses every key, so the object is not a map: a
            // `Dictionary` would admit exactly the keys the document refuses.
            Assert.Contains("public JsonElement? Closed { get; init; }", widget, StringComparison.Ordinal);
            Assert.DoesNotContain("Dictionary<string, JsonElement>? Closed", widget, StringComparison.Ordinal);

            // A key schema is stated on the map it constrains, and a pattern-keyed map the document
            // closes says the patterns are its only keys.
            Assert.Contains("public Dictionary<string, string>? Keyed { get; init; }", widget, StringComparison.Ordinal);
            Assert.Contains(
                "Every key matches the regular expression ^[a-z]+$ and is at most 8 characters.",
                widget,
                StringComparison.Ordinal);
            Assert.Contains(
                "Only a key matching a declared pattern is accepted.",
                widget,
                StringComparison.Ordinal);

            // `contains` with both counts is a sentence naming how many elements must match it.
            Assert.Contains("public List<string>? Counted { get; init; }", widget, StringComparison.Ordinal);
            Assert.Contains(
                "Between 1 and 2 elements must match {\"type\":\"string\",\"pattern\":\"^x\"}.",
                widget,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_AClosedObjectAndACountedArray_Compiles()
    {
        Assert.Empty(GeneratorHarness.Compile(GeneratorHarness.Run(("applicators.openapi.json", Applicators))));
    }

    private static GenerationResult Run(string root, string document)
    {
        var specPath = Path.Combine(root, "applicators.openapi.json");
        File.WriteAllText(specPath, document);
        return CodeGenerator.Generate(new GenerationOptions
        {
            SpecPath = specPath,
            SdkDirectory = Path.Combine(root, "sdk"),
            ContractsDirectory = Path.Combine(root, "contracts"),
        });
    }

    private static string Model(string root, string name) =>
        Assert.Single(
            Directory.GetFiles(
                Path.Combine(root, "contracts"),
                name + ".cs",
                SearchOption.AllDirectories));

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "openaidotnetcodegen-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private const string Applicators =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Applicators", "version": "1.0.0" },
          "servers": [ { "url": "https://applicators.example.test/api" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Widget": {
                "type": "object",
                "properties": {
                  "closed": { "type": "object", "unevaluatedProperties": false },
                  "counted": {
                    "type": "array",
                    "items": { "type": "string" },
                    "contains": { "type": "string", "pattern": "^x" },
                    "minContains": 1,
                    "maxContains": 2
                  },
                  "keyed": {
                    "type": "object",
                    "additionalProperties": { "type": "string" },
                    "propertyNames": { "pattern": "^[a-z]+$", "maxLength": 8 }
                  },
                  "patterned": {
                    "type": "object",
                    "patternProperties": { "^p": { "type": "string" } },
                    "unevaluatedProperties": false
                  }
                }
              }
            }
          }
        }
        """;
}