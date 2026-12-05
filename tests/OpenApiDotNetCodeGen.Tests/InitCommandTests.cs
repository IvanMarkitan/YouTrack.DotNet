using System.Text.Json.Nodes;
using OpenApiDotNetCodeGen.Cli;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the init verb: the questions, the saved answers and the file's appsettings shape.</summary>
public sealed class InitCommandTests
{
    [Fact]
    public void Init_AsksTheQuestionsAndSavesTheAnswers()
    {
        var directory = Scratch();

        // The answers name a document that does not exist, so a run that read it would fail.
        var (code, output, error) = Run(
            directory,
            Answers("", "y", "Acme.Sdk", "", "specs/acme.json", "", "Misc", ".g.cs", "1.2.3", "Ivan", "", "", "", "MIT"));

        Assert.Equal(0, code);
        Assert.Empty(error);
        Assert.Contains("project name:", output);

        var defaults = ProjectDefaults.Read(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.Equal("specs/acme.json", defaults.SpecPath);
        Assert.Equal(Path.GetFileName(directory), defaults.ProjectName);
        Assert.True(defaults.SplitProjects);
        Assert.Equal("Acme.Sdk", defaults.Namespace);
        Assert.Equal("Acme.Sdk.Contracts", defaults.ContractsNamespace);
        Assert.Equal("Misc", defaults.FallbackModelDomain);
        Assert.Equal(".g.cs", defaults.FileSuffix);
        Assert.Equal("1.2.3", defaults.PackageVersion);
        Assert.Equal("Ivan", defaults.PackageAuthor);
        Assert.Equal("MIT", defaults.PackageLicense);
        Assert.False(Directory.Exists(Path.Combine(directory, "src")));
    }

    [Fact]
    public void Init_YesWritesTheFolderDefaultsWithoutAsking()
    {
        var directory = Path.Combine(Scratch(), "Catalog");
        Directory.CreateDirectory(directory);

        var (code, output, error) = Run(directory, "", "--yes");

        Assert.Equal(0, code);
        Assert.Empty(error);
        Assert.DoesNotContain("project name:", output);

        var defaults = ProjectDefaults.Read(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.Equal("Catalog", defaults.ProjectName);
        Assert.False(defaults.SplitProjects);
        Assert.Equal("Catalog", defaults.Namespace);
        Assert.Equal("Catalog.Contracts", defaults.ContractsNamespace);
        Assert.Equal("prefix", defaults.ModelDomains);
        Assert.Equal("Shared", defaults.FallbackModelDomain);
        Assert.Equal(string.Empty, defaults.FileSuffix);
    }

    [Fact]
    public void Init_FlagsOnlyAskNothing()
    {
        var directory = Scratch();

        var (code, output, _) = Run(
            directory,
            "",
            "--spec",
            "specs/api.json",
            "--project-name",
            "Structure",
            "--namespace",
            "Structure.Sdk",
            "--split-projects");

        Assert.Equal(0, code);
        Assert.DoesNotContain("project name:", output);

        var defaults = ProjectDefaults.Read(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.Equal("specs/api.json", defaults.SpecPath);
        Assert.Equal("Structure", defaults.ProjectName);
        Assert.Equal("Structure.Sdk", defaults.Namespace);
        Assert.True(defaults.SplitProjects);
    }

    [Fact]
    public void Init_RerunUpdatesTheFileInPlaceAndKeepsTheAnswersItDidNotAskAgain()
    {
        var directory = Scratch();
        Assert.Equal(0, Run(directory, "", "--yes", "--spec", "specs/one.json", "--package-version", "1.0.0").Code);

        var (code, output, _) = Run(
            directory,
            Answers("Catalog", "", "", "", "", "", "", "", "", "", "", "", "", "MIT"));

        Assert.Equal(0, code);
        Assert.Contains("(specs/one.json)", output);

        var defaults = ProjectDefaults.Read(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.Equal("Catalog", defaults.ProjectName);
        Assert.Equal("MIT", defaults.PackageLicense);
        Assert.Equal("specs/one.json", defaults.SpecPath);
        Assert.Equal("1.0.0", defaults.PackageVersion);
    }

    [Fact]
    public void Init_BlankOptionalAnswersAreNotSaved()
    {
        var directory = Scratch();

        Assert.Equal(0, Run(directory, "", "--yes").Code);

        var text = File.ReadAllText(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.DoesNotContain("\"Spec\"", text);
        Assert.DoesNotContain("\"Package\"", text);
        Assert.Equal((byte)'{', File.ReadAllBytes(Path.Combine(directory, ProjectDefaults.FileName))[0]);
    }

    [Fact]
    public void Init_HelpNamesEveryQuestionAndItsDefault()
    {
        var (code, output, error) = Run(Scratch(), "", "--help");

        Assert.Equal(0, code);
        Assert.Empty(error);
        foreach (var line in new[]
                 {
                     "project name", "split projects", "client namespace", "contracts namespace",
                     "document path", "model domains", "fallback model domain", "file suffix",
                     "package version", "package author", "license", "packed readme",
                     "packed icon",
                 })
        {
            Assert.Contains(line, output);
        }

        Assert.Contains("the folder's own name", output);
        Assert.Contains("TODO: author", output);
    }

    [Fact]
    public void Init_RefusesAFileThatIsNotJson()
    {
        var directory = Scratch();
        File.WriteAllText(Path.Combine(directory, ProjectDefaults.FileName), "{ nope");

        var (code, _, error) = Run(directory, "", "--yes");

        Assert.Equal(2, code);
        Assert.Contains(ProjectDefaults.FileName, error);
    }

    [Fact]
    public void Init_RefusesAnUnknownKey()
    {
        var directory = Scratch();
        File.WriteAllText(
            Path.Combine(directory, ProjectDefaults.FileName),
            """{ "Project": { "Nmae": "Catalog" } }""");

        var (code, _, error) = Run(directory, "", "--yes");

        Assert.Equal(2, code);
        Assert.Contains("unknown key 'Nmae' in 'Project'", error);
    }

    [Fact]
    public void Init_WritesPascalCaseSectionsAndRealValues()
    {
        var directory = Scratch();

        Assert.Equal(0, Run(directory, "", "--yes", "--split-projects", "--package-tags", "sdk").Code);

        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, ProjectDefaults.FileName)))
            as JsonObject;
        Assert.NotNull(root);
        Assert.Equal(
            new[] { "Project", "Namespaces", "Generation", "Package" },
            root.Select(static pair => pair.Key).ToArray());
        Assert.True(((JsonObject)root["Project"]!)["SplitProjects"]!.GetValue<bool>());
        Assert.Equal("sdk", ((JsonObject)root["Package"]!)["Tags"]!.GetValue<string>());
    }

    private static (int Code, string Output, string Error) Run(
        string directory,
        string stdin,
        params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = InitCommand.Run([.. args, directory], new StringReader(stdin), output, error);
        return (code, output.ToString(), error.ToString());
    }

    private static string Answers(params string[] values) => string.Join('\n', values);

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