using System.Reflection;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the shape of <c>Generate</c>: it is five named stages composed with <c>Bind</c>, and a
/// stage that stops the run leaves the stages after it unrun, so the failure reports only what had
/// been reached when it stopped.
/// </summary>
public sealed class PipelineTests
{
    private static readonly string[] StageNames = ["Emit", "Parse", "Plan", "ReadSpec", "Validate"];

    [Fact]
    public void Generate_ReadsItsFiveStagesAsOnePipeline()
    {
        var stages = typeof(CodeGenerator)
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(static method => StageNames.Contains(method.Name))
            .OrderBy(static method => method.Name, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(StageNames, stages.Select(static method => method.Name));
        foreach (var stage in stages)
        {
            var parameters = stage.GetParameters();
            Assert.Single(parameters);
            Assert.Equal(typeof(GenerationRun), parameters[0].ParameterType);
            Assert.Equal(typeof(Result<GenerationRun, GenerationStop>), stage.ReturnType);
        }
    }

    [Fact]
    public void Generate_SchemaInvalidDocument_StopsBeforeTheLintAndTheParse()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, """
                {
                  "openapi": "3.0.3",
                  "info": { "title": "Probe", "version": "1.0" },
                  "paths": {},
                  "webhooks": {}
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                ValidateAgainstOfficialSchema = true,
            });

            Assert.Equal(GenerationStatus.SchemaInvalid, result.Status);
            Assert.NotEmpty(result.SchemaFindings);
            Assert.Empty(result.LintFindings);
            Assert.Equal(new PatchSummary(0, 0, 0, 0), result.Patch);
            Assert.Equal(0, result.ModelCount);
            Assert.Equal(0, result.OperationCount);
            Assert.False(Directory.Exists(contracts));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_LintError_StopsBeforeTheRepairPassReadsTheDocument()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, """
                {
                  "info": { "title": "Probe", "version": "1.0" },
                  "paths": {}
                }
                """);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.LintFailed, result.Status);
            Assert.Contains(result.LintFindings, static finding => finding is LintFinding.VersionMissing);
            Assert.Contains(result.LintFindings, static finding => finding.Severity == LintSeverity.Error);
            Assert.Equal(new PatchSummary(0, 0, 0, 0), result.Patch);
            Assert.Equal(0, result.ModelCount);
            Assert.Empty(result.UntypedReferences);
            Assert.False(Directory.Exists(contracts));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string WriteSpec(string directory, string json)
    {
        var path = Path.Combine(directory, "openapi.json");
        File.WriteAllText(path, json);
        return path;
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "youtrack-generator-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}