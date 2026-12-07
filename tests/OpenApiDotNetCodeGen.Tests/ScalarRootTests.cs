using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards that a component root declaring no member of its own still names a type: a scalar enum is
/// an enum, an array, map, scalar or boolean root is a wrapper holding the JSON the document wrote,
/// and a model that references one reads the root's name instead of the shape it was typed by.
/// </summary>
public sealed class ScalarRootTests
{
    [Fact]
    public void Generate_NamesOneModelPerClasslessRootKindAndRoundTripsThem()
    {
        var result = GeneratorHarness.Run(("kinds.openapi.json", Kinds));
        Assert.Empty(GeneratorHarness.Compile(result));

        var types = Emit(result);

        // One type per kind, each named after the component root it carries.
        var status = types.Single(static type => type.Name == "Status");
        Assert.True(status.IsEnum);
        Assert.Equal(["Open", "Closed"], Enum.GetNames(status));

        foreach (var name in new[] { "Tags", "Labels", "Count", "Anything" })
        {
            var wrapper = types.Single(type => type.Name == name);
            Assert.Equal(typeof(JsonElement), wrapper.GetProperty("Value")!.PropertyType);
        }

        // The enum reads and writes the texts the document lists, through the converter it carries.
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        Assert.Equal("Open", JsonSerializer.Deserialize("\"open\"", status, options)!.ToString());

        // A model that references the roots reads each one by the root's name, and each value
        // crosses the wire as the JSON the document declared at that root.
        var doc = types.Single(static type => type.Name == "Doc");
        const string json =
            """{"status":"closed","tags":["a","b"],"labels":{"k":"v"},"count":3,"anything":true}""";
        var read = JsonSerializer.Deserialize(json, doc, options);
        Assert.NotNull(read);

        Assert.Equal("Closed", doc.GetProperty("Status")!.GetValue(read)!.ToString());
        Assert.Equal("b", Raw(doc.GetProperty("Tags")!.GetValue(read))[1].GetString());
        Assert.Equal("v", Raw(doc.GetProperty("Labels")!.GetValue(read)).GetProperty("k").GetString());
        Assert.Equal(3, Raw(doc.GetProperty("Count")!.GetValue(read)).GetInt32());
        Assert.True(Raw(doc.GetProperty("Anything")!.GetValue(read)).GetBoolean());

        using var written = JsonDocument.Parse(JsonSerializer.Serialize(read, doc, options));
        Assert.Equal("closed", written.RootElement.GetProperty("status").GetString());
        Assert.Equal("v", written.RootElement.GetProperty("labels").GetProperty("k").GetString());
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

    /// <summary>The raw JSON a wrapper named after a root keeps, as its <c>Value</c> holds it.</summary>
    private static JsonElement Raw(object? wrapped) =>
        (JsonElement)wrapped!.GetType().GetProperty("Value")!.GetValue(wrapped)!;

    private const string Kinds =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Kinds", "version": "1.0" },
          "paths": {},
          "components": {
            "schemas": {
              "Status": { "type": "string", "enum": ["open", "closed"] },
              "Tags": { "type": "array", "items": { "type": "string" } },
              "Labels": { "type": "object", "additionalProperties": { "type": "string" } },
              "Count": { "type": "integer" },
              "Anything": true,
              "Doc": {
                "type": "object",
                "properties": {
                  "status": { "$ref": "#/components/schemas/Status" },
                  "tags": { "$ref": "#/components/schemas/Tags" },
                  "labels": { "$ref": "#/components/schemas/Labels" },
                  "count": { "$ref": "#/components/schemas/Count" },
                  "anything": { "$ref": "#/components/schemas/Anything" }
                }
              }
            }
          }
        }
        """;
}