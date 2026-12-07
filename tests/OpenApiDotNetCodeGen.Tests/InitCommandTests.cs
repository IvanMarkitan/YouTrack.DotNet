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
            Answers("", "y", "y", "Acme.Sdk", "", "specs/acme.json", "", "Misc", ".g.cs", "1.2.3", "Ivan", "", "", "", "", "MIT"));

        Assert.Equal(0, code);
        Assert.Empty(error);
        Assert.Contains("project name:", output);

        var defaults = ProjectDefaults.Read(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.Equal("specs/acme.json", defaults.SpecPath);
        Assert.Equal(Path.GetFileName(directory), defaults.ProjectName);
        Assert.True(defaults.SplitProjects);
        Assert.True(defaults.Container);
        Assert.Equal("Acme.Sdk", defaults.Namespace);
        Assert.Equal("Acme.Sdk.Contracts", defaults.ContractsNamespace);
        Assert.Equal("Misc", defaults.FallbackModelDomain);
        Assert.Equal(".g.cs", defaults.FileSuffix);
        Assert.Equal("1.2.3", defaults.PackageVersion);
        Assert.Equal("Ivan", defaults.PackageAuthor);
        Assert.Equal("2026", defaults.PackageCopyrightYear);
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
        Assert.True(defaults.Container);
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
            Answers("Catalog", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "MIT"));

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
                     "project name", "split projects", "container folder", "client namespace",
                     "contracts namespace", "document path", "model domains", "fallback model domain",
                     "file suffix", "package version", "package author", "package copyright year", "license",
                     "packed readme", "packed icon",
                 })
        {
            Assert.Contains(line, output);
        }

        Assert.Contains("the folder's own name", output);
        Assert.Contains("TODO: author", output);
    }

    [Fact]
    public void Init_NoContainerIsSavedAndNamedInTheReview()
    {
        var directory = Scratch();

        Assert.Equal(0, Run(directory, "", "--yes", "--no-container").Code);

        var shown = Run(directory, string.Join('\n', Enumerable.Repeat("", 31)));
        Assert.Contains("two-tree, no container", shown.Output);

        var defaults = ProjectDefaults.Read(Path.Combine(directory, ProjectDefaults.FileName));
        Assert.False(defaults.Container);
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
            new[] { "$schema", "Project", "Namespaces", "Generation", "Package" },
            root.Select(static pair => pair.Key).ToArray());
        Assert.Equal("./apigen.schema.json", root["$schema"]!.GetValue<string>());
        Assert.True(((JsonObject)root["Project"]!)["SplitProjects"]!.GetValue<bool>());
        Assert.Equal("sdk", ((JsonObject)root["Package"]!)["Tags"]!.GetValue<string>());
    }

    [Fact]
    public void Init_WritesTheSchemaBesideTheAnswers()
    {
        var directory = Scratch();

        Assert.Equal(0, Run(directory, "", "--yes").Code);

        var path = Path.Combine(directory, ProjectDefaults.SchemaFileName);
        Assert.True(File.Exists(path));
        var schema = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.Equal(
            "https://json-schema.org/draft/2020-12/schema",
            schema["$schema"]!.GetValue<string>());
        Assert.Equal(
            ProjectDefaults.SchemaReference,
            JsonNode.Parse(File.ReadAllText(Path.Combine(directory, ProjectDefaults.FileName)))!
                ["$schema"]!.GetValue<string>());

        // A rerun replaces the schema, because it describes the keys this build accepts.
        File.WriteAllText(path, "{}");
        Assert.Equal(0, Run(directory, "", "--yes").Code);
        Assert.Equal(
            "https://json-schema.org/draft/2020-12/schema",
            JsonNode.Parse(File.ReadAllText(path))!["$schema"]!.GetValue<string>());
    }

    [Fact]
    public void Schema_ListsEveryKeyTheReaderAccepts()
    {
        var root = JsonNode.Parse(ProjectDefaults.SchemaText())!.AsObject();
        var paths = new List<string>();
        foreach (var (section, node) in root["properties"]!.AsObject())
        {
            if (section == "$schema")
            {
                continue;
            }

            foreach (var (key, _) in node!.AsObject()["properties"]!.AsObject())
            {
                paths.Add($"{section}:{key}");
            }
        }

        paths.Sort(StringComparer.Ordinal);
        var keys = ProjectDefaults.Keys.Where(static key => key != "$schema").ToList();
        keys.Sort(StringComparer.Ordinal);
        Assert.Equal(keys, paths);
    }

    /// <summary>
    /// The schema describes every package value the reader accepts and keeps the empty string the
    /// writer allows for the five optional ones, while refusing a blank value and a rooted pack path.
    /// </summary>
    [Fact]
    public void Schema_DescribesEveryPackageValue()
    {
        var package = JsonNode.Parse(ProjectDefaults.SchemaText())!
            ["properties"]!["Package"]!["properties"]!.AsObject();

        Assert.Equal(
            ProjectDefaults.Keys
                .Where(static key => key.StartsWith("Package:", StringComparison.Ordinal))
                .Select(static key => key["Package:".Length..])
                .Order(StringComparer.Ordinal),
            package.Select(static pair => pair.Key).Order(StringComparer.Ordinal));

        foreach (var (name, node) in package)
        {
            Assert.False(
                string.IsNullOrWhiteSpace(node!["description"]?.GetValue<string>()),
                $"Package.{name} carries no description.");
        }

        foreach (var name in new[]
                 {
                     "ApiDescription", "Author", "ContractsDescription", "CopyrightHolder", "Description",
                 })
        {
            Assert.Equal(1, package[name]!["minLength"]!.GetValue<int>());
            Assert.Matches(package[name]!["pattern"]!.GetValue<string>(), "A value");
            Assert.DoesNotMatch(package[name]!["pattern"]!.GetValue<string>(), " ");
        }

        foreach (var name in new[] { "Icon", "Readme", "Tags", "Url" })
        {
            Assert.Null(package[name]!["minLength"]);
            if (package[name]!["pattern"] is { } pattern)
            {
                Assert.Matches(pattern.GetValue<string>(), string.Empty);
            }
        }

        var url = package["Url"]!["pattern"]!.GetValue<string>();
        Assert.Matches(url, "https://github.com/IvanMarkitan/YouTrack.DotNet");
        Assert.DoesNotMatch(url, "TODO: project URL");

        var path = package["Readme"]!["pattern"]!.GetValue<string>();
        Assert.Matches(path, "docs/package-readme.md");
        Assert.DoesNotMatch(path, "C:/readme.md");
        Assert.DoesNotMatch(path, "/readme.md");
        Assert.Equal(
            path,
            package["Icon"]!["pattern"]!.GetValue<string>());
    }

    /// <summary>
    /// The policy answer is the closed set an editor completes, so the schema lists it as an enum;
    /// a rule file has its own key rather than a fourth spelling of the policy.
    /// </summary>
    [Fact]
    public void Schema_MarksTheModelDomainPolicyAsAnEnum()
    {
        var root = JsonNode.Parse(ProjectDefaults.SchemaText())!.AsObject();
        var generation = root["properties"]!["Generation"]!["properties"]!.AsObject();

        Assert.Equal(
            new[] { ModelDomainPolicy.Prefix, ModelDomainPolicy.Flat, ModelDomainPolicy.Beside },
            generation["ModelDomains"]!["enum"]!.AsArray()
                .Select(static node => node!.GetValue<string>())
                .ToArray());
        Assert.Equal(
            "string",
            generation["ModelDomainsFile"]!["type"]!.GetValue<string>());
    }

    /// <summary>
    /// The license offers the four ids an editor completes, MIT by default, and still accepts a custom
    /// SPDX expression such as MPL-2.0.
    /// </summary>
    [Fact]
    public void Schema_OffersTheLicensesAndAllowsACustomOne()
    {
        var license = JsonNode.Parse(ProjectDefaults.SchemaText())!
            ["properties"]!["Package"]!["properties"]!["License"]!;

        Assert.Equal(
            new[] { "MIT", "Apache-2.0", "BSD-3-Clause", "GPL-3.0-or-later" },
            license["anyOf"]![0]!["enum"]!.AsArray()
                .Select(static node => node!.GetValue<string>())
                .ToArray());
        Assert.Equal("MIT", license["default"]!.GetValue<string>());

        var custom = license["anyOf"]![1]!;
        Assert.Equal("string", custom["type"]!.GetValue<string>());
        Assert.Matches(custom["pattern"]!.GetValue<string>(), "MPL-2.0");
        Assert.DoesNotMatch(custom["pattern"]!.GetValue<string>(), " ");
    }

    [Fact]
    public void Write_NamesARuleFileInItsOwnKey()
    {
        var directory = Scratch();
        var path = Path.Combine(directory, ProjectDefaults.FileName);

        new ProjectDefaults { ModelDomains = "rules/model.json" }.Write(path);

        var generation = JsonNode.Parse(File.ReadAllText(path))!["Generation"]!.AsObject();
        Assert.Null(generation["ModelDomains"]);
        Assert.Equal("rules/model.json", generation["ModelDomainsFile"]!.GetValue<string>());
    }

    [Fact]
    public void Write_KeepsACustomLicense()
    {
        var path = Path.Combine(Scratch(), ProjectDefaults.FileName);

        new ProjectDefaults { PackageLicense = "MPL-2.0" }.Write(path);

        var package = JsonNode.Parse(File.ReadAllText(path))!["Package"]!.AsObject();
        Assert.Equal("MPL-2.0", package["License"]!.GetValue<string>());
        Assert.Null(package["LicenseExpression"]);
        Assert.Equal("MPL-2.0", ProjectDefaults.Read(path).PackageLicense);
    }

    [Fact]
    public void Init_WritesARuleFilePathIntoItsOwnKey()
    {
        var directory = Scratch();

        Assert.Equal(
            0,
            Run(directory, "", "--yes", "--model-domains", "rules/model.json").Code);

        var generation = JsonNode.Parse(
            File.ReadAllText(Path.Combine(directory, ProjectDefaults.FileName)))!
            ["Generation"]!.AsObject();
        Assert.Null(generation["ModelDomains"]);
        Assert.Equal("rules/model.json", generation["ModelDomainsFile"]!.GetValue<string>());
    }

    [Fact]
    public void Read_AcceptsTheSchemaReference()
    {
        var directory = Scratch();
        var path = Path.Combine(directory, ProjectDefaults.FileName);
        File.WriteAllText(
            path,
            """
            {
              "$schema": "./apigen.schema.json",
              "Project": { "Name": "Catalog" }
            }
            """);

        var defaults = ProjectDefaults.Read(path);

        Assert.Equal("Catalog", defaults.ProjectName);
    }

    [Fact]
    public void Init_WritesTheAnswersBesideAnOldApigenConfigItRead()
    {
        var directory = Scratch();
        new ProjectDefaults { SpecPath = "specs/legacy.json", PackageVersion = "9.9.9" }
            .Write(Path.Combine(directory, ProjectDefaults.LegacyFileName));

        var (code, _, error) = Run(directory, "", "--yes");

        Assert.Equal(0, code);
        Assert.Empty(error);
        var written = Path.Combine(directory, ProjectDefaults.FileName);
        Assert.True(File.Exists(written));
        Assert.Equal(ProjectDefaults.FileName, Path.GetFileName(written));

        var defaults = ProjectDefaults.Read(written);
        Assert.Equal("specs/legacy.json", defaults.SpecPath);
        Assert.Equal("9.9.9", defaults.PackageVersion);
        Assert.True(File.Exists(Path.Combine(directory, ProjectDefaults.LegacyFileName)));
    }

    [Fact]
    public void Init_WritesTheModelDomainRulesBesideTheDocumentAndKeepsThem()
    {
        var directory = Scratch();
        var document = Path.Combine(directory, "api.json");
        File.WriteAllText(
            document,
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Acme", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "type": "object", "properties": { "name": { "type": "string" } } },
                  "PetOwner": { "type": "object", "properties": { "pet": { "$ref": "#/components/schemas/Pet" } } },
                  "InvoiceLine": { "type": "object", "properties": { "amount": { "type": "number" } } }
                }
              }
            }
            """);

        var (code, output, _) = Run(directory, "", "--yes", "--spec", "api.json");

        Assert.Equal(0, code);
        Assert.Contains("2 rule(s)", output);

        var rules = Path.Combine(directory, "api.model-domains.json");
        Assert.True(File.Exists(rules));
        var before = File.ReadAllText(rules);
        Assert.Contains("\"prefix\": \"Pet\"", before);
        Assert.Contains("\"prefix\": \"Invoice\"", before);

        var (rerun, again, _) = Run(directory, "", "--yes");

        Assert.Equal(0, rerun);
        Assert.Contains("already exists; kept", again);
        Assert.Equal(before, File.ReadAllText(rules));
    }

    [Fact]
    public void Init_WarnsAndStillSavesWhenTheDocumentIsMissing()
    {
        var directory = Scratch();

        var (code, output, error) = Run(directory, "", "--yes", "--spec", "missing.json");

        Assert.Equal(0, code);
        Assert.Empty(error);
        Assert.Contains("no such document", output);
        Assert.True(File.Exists(Path.Combine(directory, ProjectDefaults.FileName)));
        Assert.False(File.Exists(Path.Combine(directory, "missing.model-domains.json")));
    }

    [Fact]
    public void Init_WritesPascalFoldersForASnakeCaseDocument()
    {
        var directory = Scratch();
        File.WriteAllText(
            Path.Combine(directory, "api.json"),
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Snake", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "account_annual_revenue": { "type": "object", "properties": { "amount": { "type": "number" } } },
                  "account_branding_settings": { "type": "object", "properties": { "icon": { "type": "string" } } }
                }
              }
            }
            """);

        var (code, output, _) = Run(directory, "", "--yes", "--spec", "api.json");

        Assert.Equal(0, code);
        Assert.Contains("1 rule(s)", output);

        var text = File.ReadAllText(Path.Combine(directory, "api.model-domains.json"));
        Assert.Contains("\"prefix\": \"Account\"", text);
        Assert.Contains("\"folder\": \"Account\"", text);
        Assert.DoesNotContain("account_annual_revenue", text);
    }

    [Fact]
    public void Init_ReadsBackTheAnswersAndWritesOnEnter()
    {
        var directory = Scratch();

        // Blank answers keep every default, and a blank answer to the review accepts the write.
        var (code, output, error) = Run(directory, string.Join('\n', Enumerable.Repeat("", 31)));

        Assert.Equal(0, code);
        Assert.Empty(error);
        Assert.Contains($"review:     {Path.Combine(directory, ProjectDefaults.FileName)}", output);
        Assert.Contains($"  project:    {Path.GetFileName(directory)} (two-tree)", output);
        Assert.Contains("write: (Y/n)", output);
        Assert.True(File.Exists(Path.Combine(directory, ProjectDefaults.FileName)));
    }

    [Fact]
    public void Init_WritesNothingWhenTheReviewIsDeclined()
    {
        var directory = Scratch();

        // Twenty-one questions, so the twenty-second line is the review's answer.
        var answers = string.Join('\n', Enumerable.Repeat("", 21)) + "\nn";

        var (code, output, error) = Run(directory, answers);

        Assert.Equal(0, code);
        Assert.Empty(error);
        Assert.Contains("write: (Y/n)", output);
        Assert.Contains("cancelled:  nothing written.", output);
        Assert.False(File.Exists(Path.Combine(directory, ProjectDefaults.FileName)));
        Assert.False(File.Exists(Path.Combine(directory, ProjectDefaults.SchemaFileName)));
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