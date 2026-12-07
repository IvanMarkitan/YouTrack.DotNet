using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards that a <c>const</c> pins the member it types: the member is written non-nullable with the
/// value as its initializer, a bare <c>const</c> is typed from the value it holds, and a value no
/// C# literal can spell is stated in the remarks instead of being dropped.
/// </summary>
public sealed class ConstTests
{
    [Fact]
    public void Generate_AConstSchema_InitializesTheMember()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Pinned);
            Assert.True(result.Succeeded);

            // A root whose only shape is a bare `const` names one value, so it writes no class.
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "contracts"), "Label.cs", SearchOption.AllDirectories));

            var holder = File.ReadAllText(Model(root, "Holder"));

            // `kind` is required by the document, and a pinned member is still not `required`: the
            // value cannot vary, so the initializer states it and an absent field reads the same.
            Assert.Contains("public string Kind { get; init; } = \"user\";", holder, StringComparison.Ordinal);

            // A bare `const` is typed from the value it holds, at a property and through a
            // reference to a root that names no type.
            Assert.Contains("public string Label { get; init; } = \"live\";", holder, StringComparison.Ordinal);

            // A keyword written at the component a `$ref` names reaches the member the reference
            // types.
            Assert.Contains("public string Pinned { get; init; } = \"fixed\";", holder, StringComparison.Ordinal);

            Assert.Contains("public int Version { get; init; } = 3;", holder, StringComparison.Ordinal);
            Assert.Contains("public bool Enabled { get; init; } = true;", holder, StringComparison.Ordinal);
            Assert.Contains("public double Ratio { get; init; } = 0.5;", holder, StringComparison.Ordinal);

            // No C# literal holds a JSON object, so the value keeps the raw type and the remarks.
            Assert.Contains("public JsonElement? Shape { get; init; }", holder, StringComparison.Ordinal);
            Assert.Contains("The value is fixed at", holder, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_AConstSchema_RoundTripsItsValue()
    {
        var result = GeneratorHarness.Run(("pinned.openapi.json", Pinned));
        Assert.Empty(GeneratorHarness.Compile(result));

        var types = Emit(result);
        var holder = types.Single(static type => type.Name == "Holder");
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

        // A document that leaves the pinned members out reads as the values they are pinned to.
        var absent = JsonSerializer.Deserialize("{}", holder, options);
        Assert.NotNull(absent);
        Assert.Equal("user", holder.GetProperty("Kind")!.GetValue(absent));
        Assert.Equal("live", holder.GetProperty("Label")!.GetValue(absent));
        Assert.Equal("fixed", holder.GetProperty("Pinned")!.GetValue(absent));
        Assert.Equal(3, holder.GetProperty("Version")!.GetValue(absent));
        Assert.Equal(true, holder.GetProperty("Enabled")!.GetValue(absent));

        // A document that writes nothing back still carries the pinned values out, because the
        // member's initializer is the value the document fixes.
        using var written = JsonDocument.Parse(JsonSerializer.Serialize(absent, holder, options));
        var document = written.RootElement;
        Assert.Equal("user", document.GetProperty("kind").GetString());
        Assert.Equal("live", document.GetProperty("label").GetString());
        Assert.Equal("fixed", document.GetProperty("pinned").GetString());
        Assert.Equal(3, document.GetProperty("version").GetInt32());
        Assert.True(document.GetProperty("enabled").GetBoolean());
        Assert.Equal(0.5, document.GetProperty("ratio").GetDouble());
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
        var specPath = Path.Combine(root, "pinned.openapi.json");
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

    private const string Pinned =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Pinned", "version": "1.0.0" },
          "servers": [ { "url": "https://pinned.example.test/api" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Label": { "const": "live" },
              "Pinned": { "type": "string", "const": "fixed" },
              "Holder": {
                "type": "object",
                "required": ["kind"],
                "properties": {
                  "kind": { "const": "user" },
                  "label": { "$ref": "#/components/schemas/Label" },
                  "pinned": { "$ref": "#/components/schemas/Pinned" },
                  "version": { "type": "integer", "const": 3 },
                  "enabled": { "type": "boolean", "const": true },
                  "ratio": { "type": "number", "const": 0.5 },
                  "shape": { "const": { "a": 1 } }
                }
              }
            }
          }
        }
        """;
}