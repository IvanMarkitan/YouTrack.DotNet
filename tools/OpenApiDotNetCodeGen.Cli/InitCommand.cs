using System.CommandLine;
using System.CommandLine.Parsing;

namespace OpenApiDotNetCodeGen.Cli;

/// <summary>
/// The <c>init</c> verb: a questionnaire whose answers are saved to <c>apigen.config.json</c> so later
/// generate runs need no flags. It reads no document, writes nothing under <c>src/</c> and asks for
/// no token or credential. An explicit flag wins over the saved answer, which wins over the
/// documented default — the order a generate run reads the same file in.
/// </summary>
internal static class InitCommand
{
    internal static int Run(string[] args, TextReader input, TextWriter output, TextWriter error)
    {
        var options = new InitOptions();
        switch (options.Parse(args))
        {
            case ParseOutcome.Help:
                output.WriteLine(Usage.Init);
                return 0;
            case ParseOutcome.Invalid:
                error.WriteLine(options.Error);
                error.WriteLine(Usage.Init);
                return 2;
        }

        var root = Path.GetFullPath(options.Directory ?? ".");
        if (!Directory.Exists(root))
        {
            error.WriteLine($"{CliStyle.Label("error", error)}{root}: no such directory.");
            return 2;
        }

        var path = Path.Combine(root, ProjectDefaults.FileName);
        ProjectDefaults? saved = null;
        if (ProjectDefaults.Find(root) is { } savedPath)
        {
            try
            {
                saved = ProjectDefaults.Read(savedPath);
            }
            catch (ProjectDefaultsException exception)
            {
                error.WriteLine($"{CliStyle.Label("error", error)}{exception.Message}");
                return 2;
            }
        }

        var leaf = Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        string projectName = options.ProjectName ?? saved?.ProjectName ?? leaf;
        if (projectName.Length == 0)
        {
            error.WriteLine(
                $"cannot name a project after the drive root '{root}'; pass an sdk directory, " +
                "--output <folder> or --project-name <name>.");
            return 2;
        }

        var clientNamespace = options.Namespace ?? saved?.Namespace ?? NamespaceFor(projectName);
        var contractsNamespace = options.ContractsNamespace
            ?? saved?.ContractsNamespace
            ?? clientNamespace + ".Contracts";
        var splitProjects = options.SplitProjects ?? saved?.SplitProjects ?? false;
        var container = options.Container ?? saved?.Container ?? true;
        var specPath = options.SpecPath ?? saved?.SpecPath;
        var modelDomains = options.ModelDomains
            ?? saved?.ModelDomainsFile
            ?? saved?.ModelDomains
            ?? ModelDomainPolicy.Prefix;
        var fallbackModelDomain = options.FallbackModelDomain
            ?? saved?.FallbackModelDomain
            ?? GenerationOptions.DefaultFallbackModelDomain;
        var fileSuffix = options.FileSuffix ?? saved?.FileSuffix ?? GenerationOptions.DefaultFileSuffix;

        var packageVersion = options.PackageVersion ?? saved?.PackageVersion;
        var packageAuthor = options.PackageAuthor ?? saved?.PackageAuthor;
        var packageCopyrightHolder = options.PackageCopyrightHolder ?? saved?.PackageCopyrightHolder;
        var packageCopyrightYear = options.PackageCopyrightYear ?? saved?.PackageCopyrightYear;
        var packageUrl = options.PackageUrl ?? saved?.PackageUrl;
        var packageTags = options.PackageTags ?? saved?.PackageTags;
        var packageLicense = options.PackageLicense ?? saved?.PackageLicense;
        var packageDescription = options.PackageDescription ?? saved?.PackageDescription;
        var contractsDescription = options.PackageContractsDescription ?? saved?.PackageContractsDescription;
        var apiDescription = options.PackageApiDescription ?? saved?.PackageApiDescription;
        var packageReadme = options.PackageReadme ?? saved?.PackageReadme;
        var packageIcon = options.PackageIcon ?? saved?.PackageIcon;

        // A rerun asks every question again, offering the saved answer first; --yes and a run that
        // gives flags only ask nothing, so a scripted or automated call needs no stdin.
        var interactive = !options.Yes && !options.Any;
        if (interactive)
        {
            var ask = new ProjectQuestionnaire(input, output);

            projectName = ask.Text("project name", projectName, ValidateProjectName) ?? projectName;
            splitProjects = ask.Flag("split projects", splitProjects);
            container = ask.Flag("container folder", container);

            var offeredNamespace = saved?.Namespace ?? NamespaceFor(projectName);
            clientNamespace = ask.Text("client namespace", offeredNamespace, ValidateNamespace)
                ?? offeredNamespace;
            contractsNamespace = ask.Text(
                "contracts namespace",
                saved?.ContractsNamespace ?? clientNamespace + ".Contracts",
                ValidateNamespace) ?? contractsNamespace;

            specPath = Clear(ask.Text("document path", specPath, null));
            modelDomains = ask.Text("model domains", modelDomains, ValidateModelDomains) ?? modelDomains;
            fallbackModelDomain = ask.Text("fallback model domain", fallbackModelDomain, ValidateFolder)
                ?? fallbackModelDomain;
            fileSuffix = Clear(ask.Text("file suffix", fileSuffix, ValidateFileSuffix)) ?? string.Empty;

            packageVersion = Clear(ask.Text("package version", packageVersion, null));
            packageAuthor = Clear(ask.Text("package author", packageAuthor, null));
            packageCopyrightHolder = Clear(ask.Text("package copyright holder", packageCopyrightHolder, null));
            packageCopyrightYear = ask.Text(
                "package copyright year",
                packageCopyrightYear ?? GenerationOptions.DefaultPackageCopyrightYear,
                ValidateYear) ?? packageCopyrightYear;
            packageUrl = Clear(ask.Text("project URL", packageUrl, null));
            packageTags = Clear(ask.Text("package tags", packageTags, null));
            packageLicense = Clear(ask.Text("license", packageLicense, null));
            packageDescription = Clear(ask.Text("SDK description", packageDescription, null));
            contractsDescription = Clear(ask.Text("contracts description", contractsDescription, null));
            apiDescription = Clear(ask.Text("Api description", apiDescription, null));
            packageReadme = Clear(ask.Text("packed readme", packageReadme, null));
            packageIcon = Clear(ask.Text("packed icon", packageIcon, null));
        }

        // A saved document path is read from the folder being configured; one typed from another
        // shell folder is turned into the folder's own terms, so a later generate run finds it.
        if (specPath is { Length: > 0 } &&
            !File.Exists(Path.GetFullPath(specPath, root)) &&
            File.Exists(Path.GetFullPath(specPath)))
        {
            specPath = Path.GetRelativePath(root, Path.GetFullPath(specPath));
        }

        var defaults = new ProjectDefaults
        {
            SpecPath = specPath,
            ProjectName = projectName,
            SplitProjects = splitProjects,
            Container = container,
            Namespace = clientNamespace,
            ContractsNamespace = contractsNamespace,
            ModelDomains = modelDomains,
            FallbackModelDomain = fallbackModelDomain,
            FileSuffix = fileSuffix,
            PackageVersion = packageVersion,
            PackageAuthor = packageAuthor,
            PackageCopyrightHolder = packageCopyrightHolder,
            PackageCopyrightYear = packageCopyrightYear,
            PackageUrl = packageUrl,
            PackageTags = packageTags,
            PackageLicense = packageLicense,
            PackageDescription = packageDescription,
            PackageContractsDescription = contractsDescription,
            PackageApiDescription = apiDescription,
            PackageReadme = packageReadme,
            PackageIcon = packageIcon,
        };

        // An interactive run reads back the answers it is about to save and asks before writing, so a
        // mistyped package version or document path costs a keystroke rather than a written file.
        if (interactive)
        {
            WriteReview(defaults, path, output);
            if (!new ProjectQuestionnaire(input, output).Flag("write", true))
            {
                output.WriteLine($"{CliStyle.Label("cancelled", output)}nothing written.");
                return 0;
            }
        }

        defaults.Write(path);
        var schemaPath = ProjectDefaults.WriteSchema(root);

        // The rule file a `beside` run reads is written once, beside the document, from the models
        // the document declares; a rerun keeps it so later hand edits survive.
        if (specPath is { Length: > 0 })
        {
            WriteModelDomainRules(root, specPath, modelDomains, fallbackModelDomain, output);
        }

        output.WriteLine($"config:     {path}");
        output.WriteLine($"schema:     {schemaPath}");
        output.WriteLine($"project:    {projectName}");
        output.WriteLine($"namespaces: {clientNamespace}, {contractsNamespace}");
        output.WriteLine($"layout:     {(splitProjects ? "split" : "two-tree")}" +
            $"{(container ? string.Empty : ", no container")}");
        if (specPath is { Length: > 0 })
        {
            output.WriteLine($"spec:       {specPath}");
        }

        return 0;
    }

    /// <summary>
    /// Reads back the answers an interactive run is about to save, under the file they go to, so the
    /// last question is a review rather than a leap.
    /// </summary>
    private static void WriteReview(ProjectDefaults defaults, string path, TextWriter output)
    {
        output.WriteLine($"review:     {path}");
        output.WriteLine(
            $"  project:    {defaults.ProjectName} " +
            $"({(defaults.SplitProjects == true ? "split" : "two-tree")}" +
            $"{(defaults.Container == false ? ", no container" : string.Empty)})");
        output.WriteLine($"  namespaces: {defaults.Namespace}, {defaults.ContractsNamespace}");
        output.WriteLine($"  spec:       {Shown(defaults.SpecPath)}");
        output.WriteLine(
            $"  domains:    {defaults.ModelDomains} (fallback {Shown(defaults.FallbackModelDomain)})");
        output.WriteLine(
            $"  files:      {(defaults.FileSuffix is { Length: > 0 } suffix ? suffix : "plain .cs")}");
        output.WriteLine($"  packages:   {Shown(defaults.PackageVersion)}, {Shown(defaults.PackageAuthor)}");
        output.WriteLine($"  readme:     {Shown(defaults.PackageReadme)}, {Shown(defaults.PackageIcon)}");
    }

    private static string Shown(string? value) => value is { Length: > 0 } ? value : "none";

    /// <summary>
    /// Writes the model-domain rule file beside the document — the sibling a
    /// <c>--model-domains beside</c> run reads back — from the models the document declares, and
    /// keeps an existing file so a later hand edit survives a rerun. It writes no sources; a
    /// document that cannot be read only costs the rule file, and the warning says why.
    /// </summary>
    private static void WriteModelDomainRules(
        string root,
        string specPath,
        string policyName,
        string fallback,
        TextWriter output)
    {
        var documentPath = Path.GetFullPath(specPath, root);
        var rulesPath = SpecCompanionFile.ModelDomains(documentPath);

        if (File.Exists(rulesPath))
        {
            output.WriteLine($"domains:    {rulesPath} already exists; kept");
            return;
        }

        // A saved policy that names a rule file of its own already points at one; a second file
        // beside the document would be read by nothing.
        if (policyName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!File.Exists(documentPath))
        {
            output.WriteLine(
                $"warning:    {documentPath}: no such document (a saved path is read relative to " +
                $"{root}); no model-domain rules were written.");
            return;
        }

        IReadOnlyList<(string Type, string Folder)> models;
        try
        {
            var loaded = SpecLoader.Load(documentPath);
            if (loaded.Failed)
            {
                // The answers are the product of init, so an unreadable document costs only the rules.
                output.WriteLine(
                    $"warning:    {documentPath}: {loaded.Failure!.Message}; no model-domain rules were written.");
                return;
            }

            var spec = loaded.Value;
            // `beside` reads the very file being written, so the layout it is bootstrapped from is
            // the leading-word one.
            var policy = ModelDomainPolicy.For(
                policyName == ModelDomainPolicy.Beside ? ModelDomainPolicy.Prefix : policyName,
                fallback,
                documentPath);
            if (policy.Failed)
            {
                // The answers are the product of init, so an unusable policy costs only the rules.
                output.WriteLine(
                    $"warning:    {documentPath}: {policy.Failure!.Message}; no model-domain rules were written.");
                return;
            }

            models = spec.Schemas
                .Where(static schema => schema.Root is SchemaRoot.Class)
                // The folder is chosen from the class the emitter writes, not the raw key the
                // document used, so `account_annual_revenue` lands in `Account`.
                .Select(schema => Naming.Pascal(schema.Name))
                .Select(name => (Type: name, Folder: policy.Value.Resolve(name)))
                .Distinct()
                .ToList();
        }
        catch (Exception exception)
        {
            // The answers are the product of init, so an unreadable document costs only the rules.
            output.WriteLine(
                $"warning:    {documentPath}: {exception.Message}; no model-domain rules were written.");
            return;
        }

        var rules = ModelDomainFile.WriteCompact(rulesPath, models);
        output.WriteLine($"domains:    {rules} rule(s) in {rulesPath}");
    }

    /// <summary>
    /// A dotted namespace drawn from the project name: a name that already reads as one is kept,
    /// and one that does not has its words PascalCased, so <c>acme-api</c> asks for
    /// <c>AcmeApi</c>.
    /// </summary>
    private static string NamespaceFor(string projectName)
    {
        if (Naming.IsNamespace(projectName))
        {
            return projectName;
        }

        var parts = projectName
            .Split([' ', '-', '_', '.', '/', '\\'], StringSplitOptions.RemoveEmptyEntries)
            .Select(Naming.Pascal)
            .ToArray();
        return parts.Length == 0 ? "Api" : string.Join('.', parts);
    }

    /// <summary>The word <c>none</c> clears an answer, since a blank answer keeps the default.</summary>
    private static string? Clear(string? answer) =>
        answer is not null && answer.Equals("none", StringComparison.OrdinalIgnoreCase) ? null : answer;

    private static string? ValidateProjectName(string value) =>
        FileNameRules.ContainsReserved(value)
            ? "a project name cannot contain path characters; try another."
            : null;

    private static string? ValidateNamespace(string value) =>
        Naming.IsNamespace(value)
            ? null
            : "a namespace must be dotted C# identifiers, for example Acme.Sdk.";

    private static string? ValidateModelDomains(string value) =>
        value is "prefix" or "flat" or "beside" || value.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? null
            : "a model-domain policy is 'prefix', 'flat', 'beside' or a JSON rule file.";

    private static string? ValidateFolder(string value) =>
        FileNameRules.ContainsReserved(value)
            ? "a folder name cannot contain path characters; try another."
            : null;

    private static string? ValidateFileSuffix(string value) =>
        value.Length > 0 &&
        (value[0] != '.' || value.Length == 1 || FileNameRules.ContainsReserved(value))
            ? "a file suffix is an extension such as '.g.cs', or 'none' for plain .cs names."
            : null;

    private static string? ValidateYear(string value) =>
        value.Length == 4 && value.All(char.IsAsciiDigit)
            ? null
            : "a copyright year is four digits, for example 2026.";
}

/// <summary>
/// The prompts <c>init</c> asks. A blank answer keeps the value already offered, so a rerun accepts
/// every saved answer by pressing enter, and an unusable answer is reported and asked again.
/// </summary>
internal sealed class ProjectQuestionnaire(TextReader input, TextWriter output)
{
    internal string? Text(string label, string? value, Func<string, string?>? validate)
    {
        while (true)
        {
            output.Write($"{label}: ({Describe(value)}) ");
            var answer = input.ReadLine();
            if (answer is null || answer.Trim().Length == 0)
            {
                return value;
            }

            var text = answer.Trim();
            var problem = validate?.Invoke(text);
            if (problem is not null)
            {
                output.WriteLine(problem);
                continue;
            }

            return text;
        }
    }

    internal bool Flag(string label, bool value)
    {
        while (true)
        {
            output.Write($"{label}: ({(value ? "Y/n" : "y/N")}) ");
            var answer = input.ReadLine()?.Trim() ?? string.Empty;
            if (answer.Length == 0)
            {
                return value;
            }

            if (answer.Equals("y", StringComparison.OrdinalIgnoreCase) ||
                answer.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (answer.Equals("n", StringComparison.OrdinalIgnoreCase) ||
                answer.Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            output.WriteLine("answer y or n.");
        }
    }

    private static string Describe(string? value) => value is { Length: > 0 } ? value : "none";
}

/// <summary>Parses the init form: one optional directory, <c>--yes</c> and the answer flags.</summary>
internal sealed class InitOptions
{
    public string? Directory { get; private set; }

    public bool Yes { get; private set; }

    public bool Any { get; private set; }

    public string? SpecPath { get; private set; }

    public string? ProjectName { get; private set; }

    public bool? SplitProjects { get; private set; }

    public bool? Container { get; private set; }

    public string? Namespace { get; private set; }

    public string? ContractsNamespace { get; private set; }

    public string? ModelDomains { get; private set; }

    public string? FallbackModelDomain { get; private set; }

    public string? FileSuffix { get; private set; }

    public string? PackageVersion { get; private set; }

    public string? PackageAuthor { get; private set; }

    public string? PackageCopyrightHolder { get; private set; }

    public string? PackageCopyrightYear { get; private set; }

    public string? PackageUrl { get; private set; }

    public string? PackageTags { get; private set; }

    public string? PackageLicense { get; private set; }

    public string? PackageDescription { get; private set; }

    public string? PackageContractsDescription { get; private set; }

    public string? PackageApiDescription { get; private set; }

    public string? PackageReadme { get; private set; }

    public string? PackageIcon { get; private set; }

    public string? Error { get; private set; }

    public ParseOutcome Parse(string[] args)
    {
        // The tree reads the shape; the scan reads the two things it cannot: a token no verb knows,
        // and a value option whose value is really the next option, or the directory it would swallow.
        var scan = Cli.Scan(args, Cli.InitShape.Arity);
        if (scan.Outcome != ParseOutcome.Valid)
        {
            return scan.Outcome == ParseOutcome.Help ? ParseOutcome.Help : Fail(scan.Error!);
        }

        var parse = Cli.InitVerb.Parse(args);
        if (parse.Errors.Count > 0)
        {
            return Fail(
                parse.UnmatchedTokens.Count > 0
                    ? "expected at most one directory to write apigen.config.json into."
                    : parse.Errors[0].Message);
        }

        Bind(parse);
        return Check();
    }

    /// <summary>Reads every answer the tree bound, leaving null where the run gave none.</summary>
    private void Bind(ParseResult parse)
    {
        Directory = parse.GetValue(Cli.InitShape.Directory);
        Yes = parse.GetValue(Cli.InitShape.Yes);
        SpecPath = parse.GetValue(Cli.InitShape.Spec);
        ProjectName = parse.GetValue(Cli.InitShape.ProjectName);
        Namespace = parse.GetValue(Cli.InitShape.Namespace);
        ContractsNamespace = parse.GetValue(Cli.InitShape.ContractsNamespace);
        ModelDomains = parse.GetValue(Cli.InitShape.ModelDomains);
        FallbackModelDomain = parse.GetValue(Cli.InitShape.FallbackModelDomain);
        FileSuffix = parse.GetValue(Cli.InitShape.FileSuffix);
        PackageVersion = parse.GetValue(Cli.InitShape.PackageVersion);
        PackageAuthor = parse.GetValue(Cli.InitShape.PackageAuthor);
        PackageCopyrightHolder = parse.GetValue(Cli.InitShape.PackageCopyrightHolder);
        PackageCopyrightYear = parse.GetValue(Cli.InitShape.PackageCopyrightYear);
        PackageUrl = parse.GetValue(Cli.InitShape.PackageUrl);
        PackageTags = parse.GetValue(Cli.InitShape.PackageTags);
        PackageLicense = parse.GetValue(Cli.InitShape.PackageLicense);
        PackageDescription = parse.GetValue(Cli.InitShape.PackageDescription);
        PackageContractsDescription = parse.GetValue(Cli.InitShape.PackageContractsDescription);
        PackageApiDescription = parse.GetValue(Cli.InitShape.PackageApiDescription);
        PackageReadme = parse.GetValue(Cli.InitShape.PackageReadme);
        PackageIcon = parse.GetValue(Cli.InitShape.PackageIcon);

        // The two tri-state answers keep null when neither switch is given, so a saved one still wins.
        SplitProjects = Cli.Given(parse, Cli.InitShape.NoSplitProjects)
            ? false
            : Cli.Given(parse, Cli.InitShape.SplitProjects) ? true : null;
        Container = Cli.Given(parse, Cli.InitShape.NoContainer)
            ? false
            : Cli.Given(parse, Cli.InitShape.Container) ? true : null;

        // Any answer given keeps the questionnaire silent, unless it asked for it with --yes.
        Any = Cli.InitShape.All.Any(option => Cli.Given(parse, option));
    }

    /// <summary>The questions the bound answers raise: what a shape cannot state on its own.</summary>
    private ParseOutcome Check()
    {
        if (Directory is not null && string.IsNullOrWhiteSpace(Directory))
        {
            return Fail("the directory must not be empty or whitespace.");
        }

        if (SpecPath is not null && string.IsNullOrWhiteSpace(SpecPath))
        {
            return Fail("--spec needs a document path.");
        }

        if (ProjectName is not null)
        {
            if (string.IsNullOrWhiteSpace(ProjectName))
            {
                return Fail("--project-name needs a name.");
            }

            if (FileNameRules.ContainsReserved(ProjectName))
            {
                return Fail("--project-name must be a name with no path characters.");
            }
        }

        if (Namespace is not null && !Naming.IsNamespace(Namespace))
        {
            return Fail("--namespace must be a dotted C# namespace, for example Acme.Sdk.");
        }

        if (ContractsNamespace is not null && !Naming.IsNamespace(ContractsNamespace))
        {
            return Fail(
                "--contracts-namespace must be a dotted C# namespace, for example Acme.Sdk.Models.");
        }

        if (ModelDomains is not null && string.IsNullOrWhiteSpace(ModelDomains))
        {
            return Fail("--model-domains needs a value: 'prefix', 'flat', 'beside' or a rule file.");
        }

        if (FallbackModelDomain is not null &&
            (string.IsNullOrWhiteSpace(FallbackModelDomain) ||
             FileNameRules.ContainsReserved(FallbackModelDomain)))
        {
            return Fail("--fallback-model-domain needs a folder name with no path characters.");
        }

        if (FileSuffix is { Length: > 0 } tail &&
            (tail[0] != '.' || tail.Length == 1 || FileNameRules.ContainsReserved(tail)))
        {
            return Fail(
                "--file-suffix must be empty or an extension such as '.g.cs', with no path characters.");
        }

        if (Blank(PackageVersion))
        {
            return Fail("--package-version needs a value.");
        }

        if (Blank(PackageAuthor))
        {
            return Fail("--package-author needs a value.");
        }

        if (Blank(PackageCopyrightHolder))
        {
            return Fail("--package-copyright-holder needs a value.");
        }

        if (PackageCopyrightYear is { } copyrightYear &&
            (copyrightYear.Length != 4 || !copyrightYear.All(char.IsAsciiDigit)))
        {
            return Fail("--package-copyright-year must be a four-digit year.");
        }

        if (Blank(PackageDescription))
        {
            return Fail("--package-description needs a value.");
        }

        if (Blank(PackageContractsDescription))
        {
            return Fail("--package-contracts-description needs a value.");
        }

        if (Blank(PackageApiDescription))
        {
            return Fail("--package-api-description needs a value.");
        }

        return ParseOutcome.Valid;
    }

    private static bool Blank(string? value) => value is not null && string.IsNullOrWhiteSpace(value);

    private ParseOutcome Fail(string message)
    {
        Error = message;
        return ParseOutcome.Invalid;
    }
}
