using OpenApiDotNetCodeGen.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the generate command line, which is where the beside-the-document form is chosen.</summary>
public sealed class GenerateArgumentsTests
{
    [Fact]
    public void WriteModelDomains_WithoutAPath_NamesTheFileBesideTheSpec()
    {
        var (outcome, arguments) = Parse("--write-model-domains", "--compact-model-domains");

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Null(arguments.WriteModelDomains);
        Assert.True(arguments.WriteModelDomainsBeside);
        Assert.True(arguments.CompactModelDomains);
    }

    [Fact]
    public void WriteModelDomains_WithAPath_WritesThatFile()
    {
        var (outcome, arguments) = Parse("--write-model-domains", "out/domains.json");

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal("out/domains.json", arguments.WriteModelDomains);
        Assert.False(arguments.WriteModelDomainsBeside);
    }

    [Fact]
    public void WriteModelDomains_WithABlankValue_IsRefused()
    {
        var (outcome, arguments) = Parse("--write-model-domains", "");

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Contains("needs a file path", arguments.Error);
    }

    [Fact]
    public void CompactModelDomains_NeedsAWriteTarget()
    {
        var (outcome, arguments) = Parse("--compact-model-domains");

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal("--compact-model-domains needs --write-model-domains.", arguments.Error);
    }

    [Fact]
    public void ModelDomains_AcceptsTheBesidePolicy()
    {
        var (outcome, arguments) = Parse("--model-domains", "beside");

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal("beside", arguments.ModelDomains);
    }

    [Fact]
    public void SplitProjects_IsReadAndNeedsOnlyTheRoot()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "root", "--split-projects"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.True(arguments.SplitProjects);
        Assert.Equal("root", arguments.SdkDirectory);
        Assert.Null(arguments.ContractsDirectory);
        Assert.True(arguments.ToOptions("openapi.json", "root", null).SplitProjects);
    }

    [Fact]
    public void SplitProjects_RefusesAContractsDirectory()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "root", "contracts", "--split-projects"]);

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal(
            "--split-projects names the three projects itself, so no contracts directory can be given.",
            arguments.Error);
    }

    [Fact]
    public void SplitProjects_WithoutARootIsRefused()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--split-projects"]);

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal(
            "--split-projects needs an sdk directory to hold <name>Api/<name>.Api, <name>.Sdk, " +
            "<name>.Contracts and <name>.Consumer.",
            arguments.Error);
    }

    [Fact]
    public void ApiPackageDescription_IsRead()
    {
        var (outcome, arguments) = Parse("--package-api-description", "The Acme interfaces.");

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal("The Acme interfaces.", arguments.PackageApiDescription);
    }

    private static (ParseOutcome Outcome, GenerateArguments Arguments) Parse(params string[] options)
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse([.. new[] { "openapi.json", "sdk", "contracts" }, .. options]);
        return (outcome, arguments);
    }
}