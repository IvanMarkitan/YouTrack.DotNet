using OpenApiDotNetCodeGen.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards how a generate run reads the answers init saved to apigen.config.json.</summary>
public sealed class GenerateDefaultsTests
{
    [Fact]
    public void AConfigNamingTheDocumentLetsTheRunStartWithNoPositional()
    {
        var arguments = new GenerateArguments();

        Assert.Equal(ParseOutcome.Valid, arguments.Parse([]));
        Assert.Null(arguments.SpecPath);

        arguments.FillFrom(
            new ProjectDefaults
            {
                SpecPath = "specs/acme.json",
                ProjectName = "Catalog",
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Sdk.Contracts",
                ModelDomains = "beside",
                FallbackModelDomain = "Misc",
                FileSuffix = ".g.cs",
                PackageVersion = "1.2.3",
            },
            "apigen.config");

        Assert.Equal("specs/acme.json", arguments.SpecPath);
        Assert.Equal("Catalog", arguments.ProjectName);
        Assert.Equal("Acme.Sdk", arguments.Namespace);
        Assert.Equal("Acme.Sdk.Contracts", arguments.ContractsNamespace);
        Assert.Equal("beside", arguments.ModelDomains);
        Assert.Equal("Misc", arguments.FallbackModelDomain);
        Assert.Equal(".g.cs", arguments.FileSuffix);
        Assert.Equal("1.2.3", arguments.PackageVersion);
        Assert.False(arguments.SplitProjects);
    }

    [Fact]
    public void AFlagWinsOverTheSavedAnswer()
    {
        var arguments = new GenerateArguments();
        Assert.Equal(
            ParseOutcome.Valid,
            arguments.Parse(["--project-name", "Widget", "--namespace", "Widget.Sdk", "--file-suffix", ""]));

        arguments.FillFrom(
            new ProjectDefaults
            {
                ProjectName = "Catalog",
                Namespace = "Acme.Sdk",
                FileSuffix = ".g.cs",
            },
            "apigen.config");

        Assert.Equal("Widget", arguments.ProjectName);
        Assert.Equal("Widget.Sdk", arguments.Namespace);
        Assert.Equal(string.Empty, arguments.FileSuffix);
    }

    [Fact]
    public void TheFileInitWrites_DrivesTheOptionsOfTheRunItSitsIn()
    {
        var directory = Scratch();
        var path = Path.Combine(directory, ProjectDefaults.FileName);
        new ProjectDefaults
        {
            SpecPath = "specs/acme.json",
            ProjectName = "Acme",
            SplitProjects = true,
            Namespace = "Acme.Sdk",
            ContractsNamespace = "Acme.Sdk.Contracts",
            ModelDomains = "flat",
            FallbackModelDomain = "Shared",
            FileSuffix = ".g.cs",
            PackageAuthor = "Ivan",
            PackageLicense = "MIT",
        }.Write(path);

        var arguments = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, arguments.Parse([]));
        arguments.FillFrom(ProjectDefaults.Read(path), path);

        var options = arguments.ToOptions(arguments.SpecPath!, "root", null, arguments.ProjectName);

        Assert.True(options.SplitProjects);
        Assert.Equal("Acme", options.ProjectName);
        Assert.Equal("Acme.Sdk", options.Namespace);
        Assert.Equal("Acme.Sdk.Contracts", options.ContractsNamespace);
        Assert.Equal("flat", options.ModelDomains);
        Assert.Equal(".g.cs", options.FileSuffix);
        Assert.Equal("Ivan", options.PackageAuthor);
        Assert.Equal("MIT", options.PackageLicense.OrElse("not given"));
    }

    /// <summary>A rule file saved in its own key wins over the policy beside it.</summary>
    [Fact]
    public void ASavedRuleFileWinsOverThePolicyItSitsBeside()
    {
        var directory = Scratch();
        var path = Path.Combine(directory, ProjectDefaults.FileName);
        new ProjectDefaults { ModelDomains = "flat", ModelDomainsFile = "rules/acme.json" }.Write(path);

        var arguments = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, arguments.Parse([]));
        arguments.FillFrom(ProjectDefaults.Read(path), path);

        Assert.Equal(
            Path.Combine(directory, "rules", "acme.json"),
            arguments.ModelDomains);
    }

    [Fact]
    public void ASavedContainerAnswerDrivesTheRunAndAFlagWinsOverIt()
    {
        var directory = Scratch();
        var path = Path.Combine(directory, ProjectDefaults.FileName);
        new ProjectDefaults { Container = false }.Write(path);

        var saved = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, saved.Parse(["openapi.json"]));
        saved.FillFrom(ProjectDefaults.Read(path), path);
        Assert.False(saved.Container);
        Assert.False(saved.ToOptions("openapi.json", "root", null).Container);

        var given = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, given.Parse(["openapi.json", "--container"]));
        given.FillFrom(ProjectDefaults.Read(path), path);
        Assert.True(given.Container);
    }

    [Fact]
    public void AFolderThatDoesNotAnswer_KeepsTheContainer()
    {
        var arguments = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, arguments.Parse(["openapi.json"]));

        arguments.FillFrom(new ProjectDefaults { ProjectName = "Acme" }, "apigen.config.json");

        Assert.True(arguments.Container);
        Assert.True(arguments.ToOptions("openapi.json", "root", null).Container);
    }

    [Fact]
    public void ASavedSplitAnswerBesideAContractsDirectoryIsRefused()
    {
        var arguments = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, arguments.Parse(["openapi.json", "root", "contracts"]));

        arguments.FillFrom(new ProjectDefaults { SplitProjects = true }, "apigen.config");

        Assert.Equal(
            "--split-projects names the three projects itself, so no contracts directory can be given.",
            arguments.ConflictAfterDefaults());
    }

    [Fact]
    public void ASavedNameWithAPathCharacterIsRefusedNamingTheFile()
    {
        var arguments = new GenerateArguments();

        var exception = Assert.Throws<ProjectDefaultsException>(() =>
            arguments.FillFrom(new ProjectDefaults { ProjectName = "Acme/Client" }, "out/apigen.config"));

        Assert.Contains("out/apigen.config", exception.Message);
        Assert.Contains("'Project.Name'", exception.Message);
    }

    [Fact]
    public void ASavedNamespaceThatCannotBeDeclaredIsRefusedNamingTheFile()
    {
        var arguments = new GenerateArguments();

        var exception = Assert.Throws<ProjectDefaultsException>(() =>
            arguments.FillFrom(new ProjectDefaults { Namespace = "Acme..Sdk" }, "out/apigen.config.json"));

        Assert.Contains("out/apigen.config.json", exception.Message);
        Assert.Contains("'Namespaces.Client'", exception.Message);
    }

    [Fact]
    public void ASavedContractsNamespaceThatCannotBeDeclaredIsRefusedNamingTheFile()
    {
        var arguments = new GenerateArguments();

        var exception = Assert.Throws<ProjectDefaultsException>(() =>
            arguments.FillFrom(
                new ProjectDefaults { ContractsNamespace = "Acme.Sdk..Contracts" },
                "out/apigen.config.json"));

        Assert.Contains("out/apigen.config.json", exception.Message);
        Assert.Contains("'Namespaces.Contracts'", exception.Message);
    }

    [Fact]
    public void AFlagNamespacesWinsOverASavedOneItWouldRefuse()
    {
        var arguments = new GenerateArguments();
        Assert.Equal(
            ParseOutcome.Valid,
            arguments.Parse(["--namespace", "Widget.Sdk", "--contracts-namespace", "Widget.Sdk.Models"]));

        arguments.FillFrom(
            new ProjectDefaults { Namespace = "Acme..Sdk", ContractsNamespace = "Acme..Sdk..Models" },
            "apigen.config");

        Assert.Equal("Widget.Sdk", arguments.Namespace);
        Assert.Equal("Widget.Sdk.Models", arguments.ContractsNamespace);
    }

    [Fact]
    public void WithNoFile_TheRunKeepsTheGeneratorDefaults()
    {
        var arguments = new GenerateArguments();
        Assert.Equal(ParseOutcome.Valid, arguments.Parse(["openapi.json"]));

        var options = arguments.ToOptions("openapi.json", "root", null);

        Assert.Null(options.Namespace);
        Assert.Null(options.ContractsNamespace);
        Assert.Null(options.ModelDomains);
        Assert.Null(options.ProjectName);
        Assert.False(options.SplitProjects);
        Assert.Equal(GenerationOptions.DefaultFallbackModelDomain, options.FallbackModelDomain);
        Assert.Equal(GenerationOptions.DefaultFileSuffix, options.FileSuffix);
        Assert.Equal(GenerationOptions.DefaultPackageAuthor, options.PackageAuthor);
    }

    [Fact]
    public void TheNewFileIsReadBeforeAnOldApigenConfig()
    {
        var directory = Scratch();
        var legacy = Path.Combine(directory, ProjectDefaults.LegacyFileName);
        new ProjectDefaults { ProjectName = "Old" }.Write(legacy);
        Assert.Equal(legacy, ProjectDefaults.Find(directory));

        var previous = Path.Combine(directory, ProjectDefaults.PreviousFileName);
        new ProjectDefaults { ProjectName = "Earlier" }.Write(previous);
        Assert.Equal(previous, ProjectDefaults.Find(directory));

        new ProjectDefaults { ProjectName = "New" }
            .Write(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.Equal(Path.Combine(directory, ProjectDefaults.FileName), ProjectDefaults.Find(directory));
    }

    [Fact]
    public void APlainFolderHasNoSavedAnswers()
    {
        Assert.Null(ProjectDefaults.Find(Scratch()));
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "openaidotnetcodegen-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}