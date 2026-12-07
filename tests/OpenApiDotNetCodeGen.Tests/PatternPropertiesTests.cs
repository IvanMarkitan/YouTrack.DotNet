using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards that a <c>patternProperties</c> schema types a pattern-keyed map: every pattern that names
/// the same value schema makes one <c>Dictionary</c> of it, and a root whose only map shape is a
/// pattern writes no class of its own.
/// </summary>
public sealed class PatternPropertiesTests
{
    [Fact]
    public void Generate_APatternPropertiesSchema_TypesAStringKeyedMap()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Patterns);
            Assert.True(result.Succeeded);

            // A root whose only map shape is a pattern writes no class: a reference to it is the
            // map its value schema names, whether or not the document spells `type: object`.
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "contracts"), "Labels.cs", SearchOption.AllDirectories));
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "contracts"), "Pets.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(Path.Combine(root, "contracts"), "Pet.cs", SearchOption.AllDirectories));

            var holder = File.ReadAllText(Model(root, "Holder"));
            Assert.Contains(
                "public Dictionary<string, string>? Labels { get; init; }",
                holder,
                StringComparison.Ordinal);
            Assert.Contains(
                "public Dictionary<string, Pet>? Pets { get; init; }",
                holder,
                StringComparison.Ordinal);
            Assert.Contains(
                "public Dictionary<string, double>? Inline { get; init; }",
                holder,
                StringComparison.Ordinal);

            // A pattern beside an `additionalProperties` of the same value type is still one map.
            Assert.Contains(
                "public Dictionary<string, bool>? Typed { get; init; }",
                holder,
                StringComparison.Ordinal);

            // Patterns that name different value schemas leave no single value type, so the keys
            // stay strings and the values are the JSON the document allows.
            Assert.Contains(
                "public Dictionary<string, JsonElement>? Mixed { get; init; }",
                holder,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_APatternPropertiesSchema_RoundTripsItsKeysAndValues()
    {
        var result = GeneratorHarness.Run(("patterns.openapi.json", Patterns));
        Assert.Empty(GeneratorHarness.Compile(result));

        var types = Emit(result);
        var holder = types.Single(static type => type.Name == "Holder");
        var pet = types.Single(static type => type.Name == "Pet");

        // Any key the pattern matches is the map's key, and its value is the schema's model.
        const string json = """{"labels":{"a":"x","b":"y"},"pets":{"rex":{"name":"Rex"}}}""";
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        var read = JsonSerializer.Deserialize(json, holder, options);
        Assert.NotNull(read);

        var labels = Assert.IsType<Dictionary<string, string>>(holder.GetProperty("Labels")!.GetValue(read));
        Assert.Equal("x", labels["a"]);
        Assert.Equal("y", labels["b"]);

        var pets = Assert.IsAssignableFrom<System.Collections.IDictionary>(
            holder.GetProperty("Pets")!.GetValue(read));
        Assert.Equal("Rex", pet.GetProperty("Name")!.GetValue(pets["rex"]));

        // The keys the document never names are written back as the map holds them, and the value of
        // each one is the model its schema types.
        using var written = JsonDocument.Parse(JsonSerializer.Serialize(read, holder, options));
        var document = written.RootElement;
        Assert.Equal("x", document.GetProperty("labels").GetProperty("a").GetString());
        Assert.Equal("y", document.GetProperty("labels").GetProperty("b").GetString());
        Assert.Equal("Rex", document.GetProperty("pets").GetProperty("rex").GetProperty("name").GetString());
    }

    /// <summary>Compiles the run's sources and loads them, so the test reads the emitted models.</summary>
    private static IReadOnlyList<Type> Emit(GeneratorRunResult result)
    {
        var compilation = GeneratorHarness.Compilation().AddSyntaxTrees(
            result.GeneratedSources.Select(
                source => CSharpSyntaxTree.ParseText(source.SourceText, path: source.HintName)));

        using var stream = new MemoryStream();
        var outcome = compilation.Emit(stream);
        Assert.True(
            outcome.Success,
            string.Join(
                Environment.NewLine,
                outcome.Diagnostics
                    .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                    .Select(static diagnostic => diagnostic.ToString())));

        return Assembly.Load(stream.ToArray()).GetTypes();
    }

    private static GenerationResult Run(string root, string document)
    {
        var specPath = Path.Combine(root, "patterns.openapi.json");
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

    private const string Patterns =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Patterns", "version": "1.0.0" },
          "servers": [ { "url": "https://patterns.example.test/api" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Pet": { "type": "object", "properties": { "name": { "type": "string" } } },
              "Labels": { "patternProperties": { "^[a-z]+$": { "type": "string" } } },
              "Pets": {
                "type": "object",
                "patternProperties": { "^p": { "$ref": "#/components/schemas/Pet" } }
              },
              "Typed": {
                "type": "object",
                "patternProperties": { "^x-": { "type": "boolean" } },
                "additionalProperties": { "type": "boolean" }
              },
              "Mixed": {
                "type": "object",
                "patternProperties": {
                  "^s": { "type": "string" },
                  "^n": { "type": "integer" }
                }
              },
              "Holder": {
                "type": "object",
                "properties": {
                  "labels": { "$ref": "#/components/schemas/Labels" },
                  "pets": { "$ref": "#/components/schemas/Pets" },
                  "typed": { "$ref": "#/components/schemas/Typed" },
                  "mixed": { "$ref": "#/components/schemas/Mixed" },
                  "inline": {
                    "type": "object",
                    "patternProperties": { "^k": { "type": "number" } }
                  }
                }
              }
            }
          }
        }
        """;
}