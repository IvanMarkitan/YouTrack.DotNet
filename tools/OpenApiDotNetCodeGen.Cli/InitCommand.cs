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
                .Where(static schema => !schema.MapsToJsonElement && !schema.IsScalarRoot)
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
        var positional = new List<string>();

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "-h" or "--help":
                    return ParseOutcome.Help;
                case "--yes":
                    Yes = true;
                    Any = true;
                    break;
                case "--split-projects":
                    SplitProjects = true;
                    Any = true;
                    break;
                case "--no-split-projects":
                    SplitProjects = false;
                    Any = true;
                    break;
                case "--container":
                    Container = true;
                    Any = true;
                    break;
                case "--no-container":
                    Container = false;
                    Any = true;
                    break;
                case "--spec":
                    if (!Take(args, ref index, out var spec) || string.IsNullOrWhiteSpace(spec))
                    {
                        return Fail("--spec needs a document path.");
                    }

                    SpecPath = spec;
                    Any = true;
                    break;
                case "--project-name":
                    if (!Take(args, ref index, out var projectName) ||
                        string.IsNullOrWhiteSpace(projectName))
                    {
                        return Fail("--project-name needs a name.");
                    }

                    if (FileNameRules.ContainsReserved(projectName))
                    {
                        return Fail("--project-name must be a name with no path characters.");
                    }

                    ProjectName = projectName;
                    Any = true;
                    break;
                case "--namespace":
                    if (!Take(args, ref index, out var client))
                    {
                        return Fail("--namespace needs a value.");
                    }

                    if (!Naming.IsNamespace(client))
                    {
                        return Fail("--namespace must be a dotted C# namespace, for example Acme.Sdk.");
                    }

                    Namespace = client;
                    Any = true;
                    break;
                case "--contracts-namespace":
                    if (!Take(args, ref index, out var contracts))
                    {
                        return Fail("--contracts-namespace needs a value.");
                    }

                    if (!Naming.IsNamespace(contracts))
                    {
                        return Fail(
                            "--contracts-namespace must be a dotted C# namespace, for example Acme.Sdk.Models.");
                    }

                    ContractsNamespace = contracts;
                    Any = true;
                    break;
                case "--model-domains":
                    if (!Take(args, ref index, out var modelDomains) ||
                        string.IsNullOrWhiteSpace(modelDomains))
                    {
                        return Fail("--model-domains needs a value: 'prefix', 'flat', 'beside' or a rule file.");
                    }

                    ModelDomains = modelDomains;
                    Any = true;
                    break;
                case "--fallback-model-domain":
                    if (!Take(args, ref index, out var fallback) ||
                        string.IsNullOrWhiteSpace(fallback) ||
                        FileNameRules.ContainsReserved(fallback))
                    {
                        return Fail("--fallback-model-domain needs a folder name with no path characters.");
                    }

                    FallbackModelDomain = fallback;
                    Any = true;
                    break;
                case "--file-suffix":
                    if (!Take(args, ref index, out var suffix))
                    {
                        return Fail("--file-suffix needs a value; use \"\" for plain .cs names.");
                    }

                    FileSuffix = suffix;
                    Any = true;
                    break;
                case "--package-version":
                    if (!Take(args, ref index, out var packageVersion) ||
                        string.IsNullOrWhiteSpace(packageVersion))
                    {
                        return Fail("--package-version needs a value.");
                    }

                    PackageVersion = packageVersion;
                    Any = true;
                    break;
                case "--package-author":
                    if (!Take(args, ref index, out var packageAuthor) ||
                        string.IsNullOrWhiteSpace(packageAuthor))
                    {
                        return Fail("--package-author needs a value.");
                    }

                    PackageAuthor = packageAuthor;
                    Any = true;
                    break;
                case "--package-copyright-holder":
                    if (!Take(args, ref index, out var packageHolder) ||
                        string.IsNullOrWhiteSpace(packageHolder))
                    {
                        return Fail("--package-copyright-holder needs a value.");
                    }

                    PackageCopyrightHolder = packageHolder;
                    Any = true;
                    break;
                case "--package-url":
                    if (!Take(args, ref index, out var packageUrl))
                    {
                        return Fail("--package-url needs a value.");
                    }

                    PackageUrl = packageUrl;
                    Any = true;
                    break;
                case "--package-tags":
                    if (!Take(args, ref index, out var packageTags))
                    {
                        return Fail("--package-tags needs a value; use \"\" for no shared tags.");
                    }

                    PackageTags = packageTags;
                    Any = true;
                    break;
                case "--package-license":
                    if (!Take(args, ref index, out var packageLicense))
                    {
                        return Fail("--package-license needs a value; use \"\" for no license.");
                    }

                    PackageLicense = packageLicense;
                    Any = true;
                    break;
                case "--package-description":
                    if (!Take(args, ref index, out var packageDescription) ||
                        string.IsNullOrWhiteSpace(packageDescription))
                    {
                        return Fail("--package-description needs a value.");
                    }

                    PackageDescription = packageDescription;
                    Any = true;
                    break;
                case "--package-contracts-description":
                    if (!Take(args, ref index, out var contractsDescription) ||
                        string.IsNullOrWhiteSpace(contractsDescription))
                    {
                        return Fail("--package-contracts-description needs a value.");
                    }

                    PackageContractsDescription = contractsDescription;
                    Any = true;
                    break;
                case "--package-api-description":
                    if (!Take(args, ref index, out var apiDescription) ||
                        string.IsNullOrWhiteSpace(apiDescription))
                    {
                        return Fail("--package-api-description needs a value.");
                    }

                    PackageApiDescription = apiDescription;
                    Any = true;
                    break;
                case "--package-readme":
                    if (!Take(args, ref index, out var packageReadme))
                    {
                        return Fail("--package-readme needs a value; use \"\" to pack no readme.");
                    }

                    PackageReadme = packageReadme;
                    Any = true;
                    break;
                case "--package-icon":
                    if (!Take(args, ref index, out var packageIcon))
                    {
                        return Fail("--package-icon needs a value; use \"\" to pack no icon.");
                    }

                    PackageIcon = packageIcon;
                    Any = true;
                    break;
                default:
                    if (args[index].StartsWith("--", StringComparison.Ordinal))
                    {
                        return Fail($"unknown option '{args[index]}'.");
                    }

                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count > 1)
        {
            return Fail("expected at most one directory to write apigen.config.json into.");
        }

        if (positional.Exists(static value => string.IsNullOrWhiteSpace(value)))
        {
            return Fail("the directory must not be empty or whitespace.");
        }

        Directory = positional.Count == 1 ? positional[0] : null;

        if (FileSuffix is { Length: > 0 } tail &&
            (tail[0] != '.' || tail.Length == 1 || FileNameRules.ContainsReserved(tail)))
        {
            return Fail(
                "--file-suffix must be empty or an extension such as '.g.cs', with no path characters.");
        }

        return ParseOutcome.Valid;
    }

    private ParseOutcome Fail(string message)
    {
        Error = message;
        return ParseOutcome.Invalid;
    }

    private static bool Take(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length || IsOption(args[index + 1]))
        {
            value = string.Empty;
            return false;
        }

        value = args[++index];
        return true;
    }

    private static bool IsOption(string token) =>
        token.StartsWith("--", StringComparison.Ordinal) || token == "-h";
}