namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the conditional applicators: a member a branch requires stays optional in C#, because the
/// branch may not apply, and the requirement it states — along with <c>dependentRequired</c> and
/// <c>dependentSchemas</c> — is recorded as an invariant in the class remarks instead of dropped.
/// </summary>
public sealed class ConditionalTests
{
    [Fact]
    public void Generate_ABranchRequiresAMember_KeepsItOptionalAndStatesTheCondition()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Conditional);
            Assert.True(result.Succeeded);

            var order = File.ReadAllText(Model(root, "Order"));

            // `kind` is required outright, so it is a `required` member; `card` and `invoice` are
            // required by one branch each, which C# cannot express, so both stay optional.
            Assert.Contains("public required string Kind { get; init; }", order, StringComparison.Ordinal);
            Assert.Contains("public string? Card { get; init; }", order, StringComparison.Ordinal);
            Assert.Contains("public string? Invoice { get; init; }", order, StringComparison.Ordinal);
            Assert.DoesNotContain("required string? Card", order, StringComparison.Ordinal);
            Assert.DoesNotContain("required string? Invoice", order, StringComparison.Ordinal);

            // The branch requirements the members cannot carry are stated on the class, against
            // the condition that selects the branch.
            Assert.Contains(
                "The <c>card</c> field is required when <c>kind</c> is <c>\"card\"</c>.",
                order,
                StringComparison.Ordinal);
            Assert.Contains(
                "The <c>invoice</c> field is required otherwise.",
                order,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ADependentField_StatesTheInvariant()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, Conditional);
            Assert.True(result.Succeeded);

            var order = File.ReadAllText(Model(root, "Order"));

            // `dependentRequired` and the `required` list of a `dependentSchemas` entry say the
            // same thing — a field is required once another is present — and both are recorded.
            Assert.Contains(
                "The <c>reference</c> field is required when <c>card</c> is present.",
                order,
                StringComparison.Ordinal);
            Assert.Contains(
                "The <c>reference</c> field is required when <c>invoice</c> is present.",
                order,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_AConditionalSchema_Compiles()
    {
        Assert.Empty(GeneratorHarness.Compile(GeneratorHarness.Run(("conditional.openapi.json", Conditional))));
    }

    private static GenerationResult Run(string root, string document)
    {
        var specPath = Path.Combine(root, "conditional.openapi.json");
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

    private const string Conditional =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Conditional", "version": "1.0.0" },
          "servers": [ { "url": "https://conditional.example.test/api" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Order": {
                "type": "object",
                "required": ["kind"],
                "properties": {
                  "kind": { "type": "string" },
                  "card": { "type": "string" },
                  "invoice": { "type": "string" },
                  "reference": { "type": "string" }
                },
                "if": {
                  "properties": { "kind": { "const": "card" } },
                  "required": ["kind"]
                },
                "then": { "required": ["card"] },
                "else": { "required": ["invoice"] },
                "dependentRequired": { "card": ["reference"] },
                "dependentSchemas": {
                  "invoice": { "required": ["reference"] }
                }
              }
            }
          }
        }
        """;
}