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

    private static (ParseOutcome Outcome, GenerateArguments Arguments) Parse(params string[] options)
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse([.. new[] { "openapi.json", "sdk", "contracts" }, .. options]);
        return (outcome, arguments);
    }
}