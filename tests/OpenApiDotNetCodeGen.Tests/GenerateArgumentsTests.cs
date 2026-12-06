using OpenApiDotNetCodeGen.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the generate command line, which is where the beside-the-document form is chosen.</summary>
public sealed class GenerateArgumentsTests
{
    /// <summary>Cleaning the previous scaffold is on unless a run opts out.</summary>
    [Fact]
    public void Clean_IsOnByDefaultAndNoCleanTurnsItOff()
    {
        var arguments = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, arguments.Parse(["openapi.json", "root"]));
        Assert.True(arguments.Clean);

        var off = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, off.Parse(["openapi.json", "root", "--no-clean"]));
        Assert.False(off.Clean);
    }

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
    public void SplitProjects_WithoutARootKeepsTheCliToPickOne()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--split-projects"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.True(arguments.SplitProjects);
        Assert.Null(arguments.SdkDirectory);
        Assert.Null(arguments.ContractsDirectory);
    }

    [Fact]
    public void Output_NamesTheRootOfABareRun()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--output", "out/Scratch"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal("out/Scratch", arguments.OutputDirectory);
        Assert.Null(arguments.SdkDirectory);
        Assert.Null(arguments.ContractsDirectory);
    }

    [Fact]
    public void Output_NextToAnSdkDirectory_IsRefused()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "root", "--output", "elsewhere"]);

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal(
            "--output chooses the root of a run with no sdk directory, so no sdk directory can be given with it.",
            arguments.Error);
    }

    [Fact]
    public void Output_WithABlankValue_IsRefused()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--output", ""]);

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal("--output must not be empty or whitespace.", arguments.Error);
    }

    [Fact]
    public void ProjectName_NamesABareRun()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--project-name", "Acme"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal("Acme", arguments.ProjectName);
        Assert.Equal("Acme", arguments.ToOptions("openapi.json", "root", null, "Acme").ProjectName);
    }

    [Fact]
    public void ProjectName_IsAllowedForASplitRunWithARoot()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "root", "--split-projects", "--project-name", "Acme"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal("Acme", arguments.ProjectName);
        Assert.Equal("root", arguments.SdkDirectory);
    }

    [Fact]
    public void ProjectName_NextToAPairDirectory_IsRefused()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "root", "contracts", "--project-name", "Acme"]);

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal(
            "--project-name cannot name the projects of a run that gives an sdk directory, since its " +
            "folders already name them; leave the directory out or add --split-projects.",
            arguments.Error);
    }

    [Fact]
    public void ProjectName_WithAPathCharacter_IsRefused()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--project-name", "Acme/Client"]);

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal("--project-name must be a name with no path characters.", arguments.Error);
    }

    [Fact]
    public void ProjectName_WithABlankValue_IsRefused()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--project-name", ""]);

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal("--project-name must not be empty or whitespace.", arguments.Error);
    }

    [Fact]
    public void ApiPackageDescription_IsRead()
    {
        var (outcome, arguments) = Parse("--package-api-description", "The Acme interfaces.");

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal("The Acme interfaces.", arguments.PackageApiDescription);
    }

    [Fact]
    public void PackageUrl_WithAnEmptyValue_LeavesThePropertyOut()
    {
        var (outcome, arguments) = Parse("--package-url", "");

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.Equal(string.Empty, arguments.PackageUrl);
        Assert.Equal(
            string.Empty,
            arguments.ToOptions("openapi.json", "root", null).PackageUrl.OrElse("not given"));
    }

    [Fact]
    public void PackageValues_NotGiven_AreNoneRatherThanAPlaceholder()
    {
        var (outcome, arguments) = Parse();

        Assert.Equal(ParseOutcome.Valid, outcome);

        var options = arguments.ToOptions("openapi.json", "root", null);

        Assert.True(options.PackageUrl.IsNone);
        Assert.True(options.PackageTags.IsNone);
        Assert.True(options.PackageLicense.IsNone);
        Assert.True(options.PackageReadme.IsNone);
        Assert.True(options.PackageIcon.IsNone);
    }

    [Fact]
    public void PackageUrl_WithABlankValue_IsRefused()
    {
        var (outcome, arguments) = Parse("--package-url", "   ");

        Assert.Equal(ParseOutcome.Invalid, outcome);
        Assert.Equal("--package-url must be empty or a URL, not whitespace.", arguments.Error);
    }

    [Fact]
    public void Scaffold_IsOnByDefault()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.True(arguments.Scaffold);
        Assert.True(arguments.ToOptions("openapi.json", "root", null).Scaffold);
    }

    [Fact]
    public void NoScaffold_WritesOnlyTheSources()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "--no-scaffold"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.False(arguments.Scaffold);
        Assert.False(arguments.ToOptions("openapi.json", "root", null).Scaffold);
    }

    [Fact]
    public void Container_IsOnByDefault()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.True(arguments.Container);
        Assert.True(arguments.ToOptions("openapi.json", "root", null).Container);
    }

    [Fact]
    public void NoContainer_WritesTheProjectsInTheRootItself()
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse(["openapi.json", "root", "--split-projects", "--no-container"]);

        Assert.Equal(ParseOutcome.Valid, outcome);
        Assert.False(arguments.Container);
        Assert.False(arguments.ToOptions("openapi.json", "root", null).Container);
    }

    private static (ParseOutcome Outcome, GenerateArguments Arguments) Parse(params string[] options)
    {
        var arguments = new GenerateArguments();
        var outcome = arguments.Parse([.. new[] { "openapi.json", "sdk", "contracts" }, .. options]);
        return (outcome, arguments);
    }
}