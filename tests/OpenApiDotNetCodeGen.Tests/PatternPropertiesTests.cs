using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards that a <c>patternProperties</c> schema types a pattern-keyed map: every pattern that names
/// the same value schema makes one <c>Dictionary</c> of it, and a root whose map shape is a pattern
/// carries a type named after it.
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

            // A root whose map shape is a pattern carries a type named after it, so a reference to
            // it reads the root's name instead of re-typing the map at each use site; a pattern
            // written inline at a property is still the map its value schema names.
            Assert.Single(Directory.GetFiles(Path.Combine(root, "contracts"), "Labels.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(Path.Combine(root, "contracts"), "Pets.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(Path.Combine(root, "contracts"), "Pet.cs", SearchOption.AllDirectories));

            var holder = File.ReadAllText(Model(root, "Holder"));
            Assert.Contains(
                "public Labels? Labels { get; init; }",
                holder,
                StringComparison.Ordinal);
            Assert.Contains(
                "public Pets? Pets { get; init; }",
                holder,
                StringComparison.Ordinal);
            Assert.Contains(
                "public Dictionary<string, double>? Inline { get; init; }",
                holder,
                StringComparison.Ordinal);

            // A pattern beside an `additionalProperties` of the same value type is still one map,
            // carried by the root's own name.
            Assert.Contains(
                "public Typed? Typed { get; init; }",
                holder,
                StringComparison.Ordinal);

            // Patterns that name different value schemas leave no single value type, so the keys
            // stay strings and the values are the JSON the document allows.
            Assert.Contains(
                "public Mixed? Mixed { get; init; }",
                holder,
                StringComparison.Ordinal);

            Assert.Contains(
                "public JsonElement Value { get; }",
                File.ReadAllText(Model(root, "Labels")),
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

        // Any key the pattern matches is the map's key, and its value is the schema's model.
        const string json = """{"labels":{"a":"x","b":"y"},"pets":{"rex":{"name":"Rex"}}}""";
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        var read = JsonSerializer.Deserialize(json, holder, options);
        Assert.NotNull(read);

        var labels = Raw(holder.GetProperty("Labels")!.GetValue(read));
        Assert.Equal("x", labels.GetProperty("a").GetString());
        Assert.Equal("y", labels.GetProperty("b").GetString());

        var pets = Raw(holder.GetProperty("Pets")!.GetValue(read));
        Assert.Equal("Rex", pets.GetProperty("rex").GetProperty("name").GetString());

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

    /// <summary>The raw JSON a named map root holds, as the wrapper the document's name declares it keeps it.</summary>
    private static JsonElement Raw(object? wrapped) =>
        (JsonElement)wrapped!.GetType().GetProperty("Value")!.GetValue(wrapped)!;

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