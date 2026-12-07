using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards that a <c>prefixItems</c> list types a tuple by position: each position becomes a member of
/// a positional record, <c>items: false</c> refuses a longer array, and a tail schema becomes the list
/// the elements past the positions are kept in.
/// </summary>
public sealed class TupleTests
{
    [Fact]
    public void Generate_APrefixItemsSchema_WritesAPositionalRecord()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Tuples);

            Assert.True(result.Succeeded);
            Assert.DoesNotContain(
                result.LintFindings,
                static finding => finding is LintFinding.FalseSchemaAcceptsNoValue);

            // Each position is a member named after it, and the record reads and writes the array
            // through a converter of its own rather than as an object.
            var point = File.ReadAllText(Model(root, "Point"));
            Assert.Contains(
                "public partial record Point(double? Item1, double? Item2)",
                point,
                StringComparison.Ordinal);
            Assert.Contains("[JsonConverter(typeof(Point.Converter))]", point, StringComparison.Ordinal);
            Assert.Contains(
                "private sealed class Converter : JsonConverter<Point>",
                point,
                StringComparison.Ordinal);
            Assert.Contains("<remarks>At most 2 elements.</remarks>", point, StringComparison.Ordinal);

            // The positions are the longest array the document accepts, and the converter refuses
            // the element past them.
            Assert.Contains(
                "throw new JsonException(\"A Point holds 2 elements and no more.\");",
                point,
                StringComparison.Ordinal);

            // A position the document describes carries that sentence, and a tail schema becomes the
            // list the elements past the positions are kept in.
            var path = File.ReadAllText(Model(root, "Path"));
            Assert.Contains(
                "public partial record Path(string? Item1, List<int>? AdditionalItems)",
                path,
                StringComparison.Ordinal);
            Assert.Contains("<param name=\"Item1\">The head.</param>", path, StringComparison.Ordinal);
            Assert.DoesNotContain("and no more", path, StringComparison.Ordinal);

            // `minItems` decides which positions the record requires: the first is required and the
            // second is not, and the member that holds the tuple says how many elements it takes.
            var tags = File.ReadAllText(Model(root, "MeasuresTags"));
            Assert.Contains(
                "public partial record MeasuresTags(string Item1, int? Item2)",
                tags,
                StringComparison.Ordinal);
            Assert.Contains("<remarks>Between 1 and 2 elements.</remarks>", tags, StringComparison.Ordinal);

            var measures = File.ReadAllText(Model(root, "Measures"));
            Assert.Contains("<remarks>At most 2 elements.</remarks>", measures, StringComparison.Ordinal);
            Assert.Contains("<remarks>Between 1 and 2 elements.</remarks>", measures, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_APrefixItemsSchema_RoundTripsAsTheArrayItDescribes()
    {
        // The tuple crosses the wire as a JSON array, so the proof is a read and a write: a record
        // read from the array writes the same array back, and one element too many is refused.
        var result = GeneratorHarness.Run(("tuples.openapi.json", Tuples));
        Assert.Empty(GeneratorHarness.Compile(result));

        var types = Emit(result);
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        var point = types.Single(static type => type.Name == "Point");
        var path = types.Single(static type => type.Name == "Path");

        var read = JsonSerializer.Deserialize("[1.5,-2]", point, options);
        Assert.NotNull(read);
        Assert.Equal(1.5, Assert.IsType<double>(point.GetProperty("Item1")!.GetValue(read)));
        Assert.Equal(-2, Assert.IsType<double>(point.GetProperty("Item2")!.GetValue(read)));
        Assert.Equal("[1.5,-2]", JsonSerializer.Serialize(read, point, options));

        // A position the document leaves out holds nothing, and writing the record back keeps the
        // array the length it had rather than padding it with nulls.
        var shorter = JsonSerializer.Deserialize("[]", point, options);
        Assert.NotNull(shorter);
        Assert.Null(point.GetProperty("Item1")!.GetValue(shorter));
        Assert.Equal("[]", JsonSerializer.Serialize(shorter, point, options));

        var longer = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize("[1,2,3]", point, options));
        Assert.Contains("holds 2 elements and no more", longer.Message, StringComparison.Ordinal);

        // The elements past the typed position are kept in the list the tail schema types.
        var tail = JsonSerializer.Deserialize("[\"head\",1,2]", path, options);
        Assert.NotNull(tail);
        Assert.Equal("head", path.GetProperty("Item1")!.GetValue(tail));
        var additional = Assert.IsType<List<int>>(path.GetProperty("AdditionalItems")!.GetValue(tail));
        Assert.Equal(new[] { 1, 2 }, additional);
        Assert.Equal("[\"head\",1,2]", JsonSerializer.Serialize(tail, path, options));
    }

    /// <summary>Compiles the run's sources and loads them, so the test calls the emitted converter.</summary>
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
        var specPath = Path.Combine(root, "tuples.openapi.json");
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

    private const string Tuples =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Tuples", "version": "1.0.0" },
          "servers": [ { "url": "https://tuples.example.test/api" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Point": {
                "type": "array",
                "prefixItems": [ { "type": "number" }, { "type": "number" } ],
                "items": false
              },
              "Path": {
                "type": "array",
                "prefixItems": [ { "type": "string", "description": "The head." } ],
                "items": { "type": "integer" }
              },
              "Measures": {
                "type": "object",
                "properties": {
                  "point": { "$ref": "#/components/schemas/Point" },
                  "tags": {
                    "type": "array",
                    "prefixItems": [ { "type": "string" }, { "type": "integer" } ],
                    "minItems": 1,
                    "items": false
                  }
                }
              }
            }
          }
        }
        """;
}