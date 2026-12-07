using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards that a union whose members share no discriminated base is carried by a type of the
/// document's own: the emitted model property names it, the value it holds is the JSON the document
/// wrote, and its members read the shape a caller narrows to.
/// </summary>
public sealed class UnionValueTests
{
    [Fact]
    public void Generate_AUnionWithNoBase_TypesThePositionAsTheUnionValue()
    {
        var result = GeneratorHarness.Run(("unions.openapi.json", Unions));
        Assert.Empty(GeneratorHarness.Compile(result));

        var holder = result.GeneratedSources.Single(
            static source => source.HintName.EndsWith("Holder.cs", StringComparison.Ordinal));
        var text = holder.SourceText.ToString();
        Assert.Contains("public UnionValue? Value { get; init; }", text, StringComparison.Ordinal);
        Assert.Contains("public UnionValue? Inline { get; init; }", text, StringComparison.Ordinal);

        // The wrapper is one file of the contracts tree, written beside the models.
        Assert.Contains(
            result.GeneratedSources,
            static source => source.HintName.EndsWith("UnionValue.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_AStringOrObjectUnion_ReadsTheMemberItHolds()
    {
        var result = GeneratorHarness.Run(("unions.openapi.json", Unions));
        Assert.Empty(GeneratorHarness.Compile(result));

        var types = Emit(result);
        var holder = types.Single(static type => type.Name == "Holder");
        var wrapper = types.Single(static type => type.Name == "UnionValue");
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

        var text = Read(holder, """{"value":"note"}""", options);
        var textValue = holder.GetProperty("Value")!.GetValue(text)!;
        Assert.Equal(wrapper, textValue.GetType());
        Assert.True((bool)Member(wrapper, textValue, "IsString")!);
        Assert.False((bool)Member(wrapper, textValue, "IsObject")!);
        Assert.Equal("note", Call(wrapper, textValue, "AsString"));

        var structured = Read(holder, """{"value":{"id":7}}""", options);
        var objectValue = holder.GetProperty("Value")!.GetValue(structured)!;
        Assert.True((bool)Member(wrapper, objectValue, "IsObject")!);
        Assert.Null(Call(wrapper, objectValue, "AsString"));
        var carried = Assert.IsType<JsonElement>(Call(wrapper, objectValue, "AsObject"));
        Assert.Equal(7, carried.GetProperty("id").GetInt32());

        // The value is written back as the shape the document wrote, not as a wrapped object.
        var writtenText = Written(text, holder, options);
        Assert.Equal("note", writtenText.GetProperty("value").GetString());

        var writtenObject = Written(structured, holder, options);
        Assert.Equal(7, writtenObject.GetProperty("value").GetProperty("id").GetInt32());
    }

    [Fact]
    public void Generate_ADocumentThatDeclaresUnionValue_KeepsTheCarrierClearOfIt()
    {
        const string clash =
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Clash", "version": "1.0" },
              "servers": [ { "url": "https://clash.example.test/api" } ],
              "paths": {},
              "components": {
                "schemas": {
                  "UnionValue": { "type": "object", "properties": { "id": { "type": "string" } } },
                  "Either": { "oneOf": [ { "type": "string" }, { "type": "integer" } ] },
                  "Holder": {
                    "type": "object",
                    "properties": { "either": { "$ref": "#/components/schemas/Either" } }
                  }
                }
              }
            }
            """;

        var result = GeneratorHarness.Run(("clash.openapi.json", clash));
        Assert.Empty(GeneratorHarness.Compile(result));

        var holder = result.GeneratedSources.Single(
            static source => source.HintName.EndsWith("Holder.cs", StringComparison.Ordinal));
        Assert.Contains(
            "public UnionValue2? Either { get; init; }",
            holder.SourceText.ToString(),
            StringComparison.Ordinal);
        Assert.Contains(
            result.GeneratedSources,
            static source => source.HintName.EndsWith("UnionValue2.cs", StringComparison.Ordinal));
    }

    private static object Read(Type holder, string json, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize(json, holder, options)
        ?? throw new InvalidOperationException($"The holder did not read {json}.");

    private static object? Member(Type type, object value, string member) =>
        type.GetProperty(member)!.GetValue(value);

    private static object? Call(Type type, object value, string member) =>
        type.GetMethod(member)!.Invoke(value, null);

    /// <summary>The JSON a read holder is written back as, as an element a test reads by name.</summary>
    private static JsonElement Written(object holder, Type type, JsonSerializerOptions options)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(holder, type, options));
        return document.RootElement.Clone();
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

    private const string Unions =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Unions", "version": "1.0.0" },
          "servers": [ { "url": "https://unions.example.test/api" } ],
          "paths": {
            "/holders": {
              "get": {
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Holder" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Text": {
                "oneOf": [ { "type": "string" }, { "type": "object" } ]
              },
              "Holder": {
                "type": "object",
                "properties": {
                  "value": { "$ref": "#/components/schemas/Text" },
                  "inline": { "oneOf": [ { "type": "integer" }, { "type": "boolean" } ] }
                }
              }
            }
          }
        }
        """;
}