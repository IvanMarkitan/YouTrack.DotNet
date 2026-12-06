namespace OpenApiDotNetCodeGen.Cli;

internal enum ParseOutcome
{
    Valid,
    Help,
    Invalid,
}

/// <summary>Parses the generate form: positional paths plus the naming options.</summary>
internal sealed class GenerateArguments
{
    public string? SpecPath { get; private set; }

    public string? SdkDirectory { get; private set; }

    public string? ContractsDirectory { get; private set; }

    public string? OutputDirectory { get; private set; }

    public string? ProjectName { get; private set; }

    public bool ValidateSchema { get; private set; }

    public string? Namespace { get; private set; }

    public string? ContractsNamespace { get; private set; }

    public string? ClientClassName { get; private set; }

    public string? ApiInterfaceName { get; private set; }

    public string? DiscriminatorAttributeName { get; private set; }

    public string? ServiceName { get; private set; }

    public string? FallbackBaseUrl { get; private set; }

    public string? ModelDomains { get; private set; }

    public string? FallbackModelDomain { get; private set; }

    public string? WriteModelDomains { get; private set; }

    public bool WriteModelDomainsBeside { get; private set; }

    public bool CompactModelDomains { get; private set; }

    public bool StrictModelDomains { get; private set; }

    public string? JsonSchemaDirectory { get; private set; }

    public string FileSuffix { get; private set; } = GenerationOptions.DefaultFileSuffix;

    public bool Scaffold { get; private set; } = true;

    public bool Clean { get; private set; } = true;

    public bool SplitProjects { get; private set; }

    public bool Container { get; private set; } = true;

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

    // An empty suffix is the default too, so the run has to remember whether --file-suffix was given
    // before a saved answer may fill it.
    private bool _fileSuffixGiven;

    // A container is the default too, so --container and --no-container are remembered the same way.
    private bool _containerGiven;

    public ParseOutcome Parse(string[] args)
    {
        var positional = new List<string>();

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "-h" or "--help":
                    return ParseOutcome.Help;
                case "--validate":
                    ValidateSchema = true;
                    break;
                case "--namespace":
                    if (!Take(args, ref index, out var ns))
                    {
                        return Fail("--namespace needs a value.");
                    }

                    if (!Naming.IsNamespace(ns))
                    {
                        return Fail("--namespace must be a dotted C# namespace, for example Acme.Sdk.");
                    }

                    Namespace = ns;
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
                    break;
                case "--client":
                    if (!Take(args, ref index, out var client))
                    {
                        return Fail("--client needs a value.");
                    }

                    if (!Naming.IsIdentifier(client))
                    {
                        return Fail("--client must be a C# identifier, for example AcmeClient.");
                    }

                    ClientClassName = client;
                    break;
                case "--interface":
                    if (!Take(args, ref index, out var api))
                    {
                        return Fail("--interface needs a value.");
                    }

                    if (!Naming.IsIdentifier(api))
                    {
                        return Fail("--interface must be a C# identifier, for example IAcmeApi.");
                    }

                    ApiInterfaceName = api;
                    break;
                case "--discriminator":
                    if (!Take(args, ref index, out var discriminator))
                    {
                        return Fail("--discriminator needs a value.");
                    }

                    if (!Naming.IsIdentifier(discriminator))
                    {
                        return Fail("--discriminator must be a C# identifier, for example AcmeDiscriminator.");
                    }

                    DiscriminatorAttributeName = discriminator;
                    break;
                case "--service":
                    if (!Take(args, ref index, out var service))
                    {
                        return Fail("--service needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(service))
                    {
                        return Fail("--service must not be empty or whitespace.");
                    }

                    ServiceName = service;
                    break;
                case "--base-url":
                    if (!Take(args, ref index, out var baseUrl))
                    {
                        return Fail("--base-url needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(baseUrl))
                    {
                        return Fail("--base-url must not be empty or whitespace.");
                    }

                    FallbackBaseUrl = baseUrl;
                    break;
                case "--file-suffix":
                    if (!Take(args, ref index, out var suffix))
                    {
                        return Fail("--file-suffix needs a value; use \"\" for plain .cs names.");
                    }

                    FileSuffix = suffix;
                    _fileSuffixGiven = true;
                    break;
                case "--model-domains":
                    if (!Take(args, ref index, out var modelDomains))
                    {
                        return Fail("--model-domains needs a value: 'flat', 'prefix', 'beside' or a rule file.");
                    }

                    ModelDomains = modelDomains;
                    break;
                case "--fallback-model-domain":
                    if (!Take(args, ref index, out var fallbackModelDomain) ||
                        string.IsNullOrWhiteSpace(fallbackModelDomain))
                    {
                        return Fail("--fallback-model-domain needs a folder name.");
                    }

                    if (FileNameRules.ContainsReserved(fallbackModelDomain))
                    {
                        return Fail("--fallback-model-domain must be a folder name with no path characters.");
                    }

                    FallbackModelDomain = fallbackModelDomain;
                    break;
                case "--write-model-domains":
                    // No value writes the file beside the document, named after the spec's platform.
                    if (index + 1 < args.Length && !IsOption(args[index + 1]))
                    {
                        if (string.IsNullOrWhiteSpace(args[index + 1]))
                        {
                            return Fail("--write-model-domains needs a file path.");
                        }

                        WriteModelDomains = args[++index];
                    }
                    else
                    {
                        WriteModelDomainsBeside = true;
                    }

                    break;
                case "--compact-model-domains":
                    CompactModelDomains = true;
                    break;
                case "--strict-model-domains":
                    StrictModelDomains = true;
                    break;
                case "--json-schema":
                    if (!Take(args, ref index, out var jsonSchema) ||
                        string.IsNullOrWhiteSpace(jsonSchema))
                    {
                        return Fail("--json-schema needs a directory.");
                    }

                    JsonSchemaDirectory = jsonSchema;
                    break;
                case "--scaffold":
                    Scaffold = true;
                    break;
                case "--no-scaffold":
                    Scaffold = false;
                    break;
                case "--clean":
                    Clean = true;
                    break;
                case "--no-clean":
                    Clean = false;
                    break;
                case "--split-projects":
                    SplitProjects = true;
                    break;
                case "--container":
                    Container = true;
                    _containerGiven = true;
                    break;
                case "--no-container":
                    Container = false;
                    _containerGiven = true;
                    break;
                case "--output":
                    if (!Take(args, ref index, out var outputDirectory))
                    {
                        return Fail("--output needs a directory.");
                    }

                    if (string.IsNullOrWhiteSpace(outputDirectory))
                    {
                        return Fail("--output must not be empty or whitespace.");
                    }

                    OutputDirectory = outputDirectory;
                    break;
                case "--project-name":
                    if (!Take(args, ref index, out var projectName))
                    {
                        return Fail("--project-name needs a name.");
                    }

                    if (string.IsNullOrWhiteSpace(projectName))
                    {
                        return Fail("--project-name must not be empty or whitespace.");
                    }

                    if (FileNameRules.ContainsReserved(projectName))
                    {
                        return Fail("--project-name must be a name with no path characters.");
                    }

                    ProjectName = projectName;
                    break;
                case "--package-version":
                    if (!Take(args, ref index, out var packageVersion))
                    {
                        return Fail("--package-version needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(packageVersion))
                    {
                        return Fail("--package-version must not be empty or whitespace.");
                    }

                    PackageVersion = packageVersion;
                    break;
                case "--package-author":
                    if (!Take(args, ref index, out var packageAuthor))
                    {
                        return Fail("--package-author needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(packageAuthor))
                    {
                        return Fail("--package-author must not be empty or whitespace.");
                    }

                    PackageAuthor = packageAuthor;
                    break;
                case "--package-copyright-holder":
                    if (!Take(args, ref index, out var packageHolder))
                    {
                        return Fail("--package-copyright-holder needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(packageHolder))
                    {
                        return Fail("--package-copyright-holder must not be empty or whitespace.");
                    }

                    PackageCopyrightHolder = packageHolder;
                    break;
                case "--package-url":
                    if (!Take(args, ref index, out var packageUrl))
                    {
                        return Fail("--package-url needs a value.");
                    }

                    // An empty URL is the documented way to leave the property out, so only a blank
                    // value is refused; the four sibling flags read "" the same way.
                    if (packageUrl.Length > 0 && string.IsNullOrWhiteSpace(packageUrl))
                    {
                        return Fail("--package-url must be empty or a URL, not whitespace.");
                    }

                    PackageUrl = packageUrl;
                    break;
                case "--package-tags":
                    if (!Take(args, ref index, out var packageTags))
                    {
                        return Fail("--package-tags needs a value; use \"\" for no shared tags.");
                    }

                    PackageTags = packageTags;
                    break;
                case "--package-license":
                    if (!Take(args, ref index, out var packageLicense))
                    {
                        return Fail("--package-license needs a value; use \"\" for no license.");
                    }

                    PackageLicense = packageLicense;
                    break;
                case "--package-description":
                    if (!Take(args, ref index, out var packageDescription))
                    {
                        return Fail("--package-description needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(packageDescription))
                    {
                        return Fail("--package-description must not be empty or whitespace.");
                    }

                    PackageDescription = packageDescription;
                    break;
                case "--package-contracts-description":
                    if (!Take(args, ref index, out var contractsDescription))
                    {
                        return Fail("--package-contracts-description needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(contractsDescription))
                    {
                        return Fail("--package-contracts-description must not be empty or whitespace.");
                    }

                    PackageContractsDescription = contractsDescription;
                    break;
                case "--package-api-description":
                    if (!Take(args, ref index, out var apiDescription))
                    {
                        return Fail("--package-api-description needs a value.");
                    }

                    if (string.IsNullOrWhiteSpace(apiDescription))
                    {
                        return Fail("--package-api-description must not be empty or whitespace.");
                    }

                    PackageApiDescription = apiDescription;
                    break;
                case "--package-readme":
                    if (!Take(args, ref index, out var packageReadme))
                    {
                        return Fail("--package-readme needs a value; use \"\" to pack no readme.");
                    }

                    PackageReadme = packageReadme;
                    break;
                case "--package-icon":
                    if (!Take(args, ref index, out var packageIcon))
                    {
                        return Fail("--package-icon needs a value; use \"\" to pack no icon.");
                    }

                    PackageIcon = packageIcon;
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

        // No positional is valid here: a run whose folder carries an apigen.config.json takes the document
        // from that file, and the caller reports the missing document when the file offers none.
        if (positional.Count > 3)
        {
            return Fail("expected <openapi.json|yaml> [sdk-directory] [contracts-directory].");
        }

        // Path.GetFullPath rejects an empty or blank value with an ArgumentException, so a path is
        // refused here where every other bad argument is.
        if (positional.Exists(static value => string.IsNullOrWhiteSpace(value)))
        {
            return Fail("the spec, sdk and contracts paths must not be empty or whitespace.");
        }

        if (positional.Count > 0)
        {
            SpecPath = positional[0];
            SdkDirectory = positional.Count >= 2 ? positional[1] : null;
            ContractsDirectory = positional.Count == 3 ? positional[2] : null;
        }

        if (FileSuffix.Length > 0 &&
            (FileSuffix[0] != '.' ||
             FileSuffix.Length == 1 ||
             FileNameRules.ContainsReserved(FileSuffix)))
        {
            return Fail(
                "--file-suffix must be empty or an extension such as '.g.cs', with no path characters.");
        }

        if (CompactModelDomains && WriteModelDomains is null && !WriteModelDomainsBeside)
        {
            return Fail("--compact-model-domains needs --write-model-domains.");
        }

        // --output stands in for the working directory of a run that gives no sdk path, and the sdk
        // path is where that run would otherwise land, so the two cannot be given together.
        if (OutputDirectory is not null && SdkDirectory is not null)
        {
            return Fail(
                "--output chooses the root of a run with no sdk directory, so no sdk directory can be given with it.");
        }

        // A two-tree run takes its project names from the two folders it is given, so a name of its
        // own would sit in folders called something else. A split run names its projects itself.
        if (ProjectName is not null && SdkDirectory is not null && !SplitProjects)
        {
            return Fail(
                "--project-name cannot name the projects of a run that gives an sdk directory, since its " +
                "folders already name them; leave the directory out or add --split-projects.");
        }

        // A split run names its three folders itself, so a contracts path has nowhere to go. The root
        // may be left out: the CLI falls back to the repository's src, as it does for the pair.
        if (ConflictAfterDefaults() is { } conflict)
        {
            return Fail(conflict);
        }

        return ParseOutcome.Valid;
    }

    /// <summary>
    /// Fills the answers the run did not give from the <c>apigen.config.json</c> it read, so an explicit
    /// flag wins over the file and the file wins over the derivation the run would otherwise make.
    /// </summary>
    public void FillFrom(ProjectDefaults defaults, string configPath)
    {
        // The name becomes a folder the run creates, so a saved one is held to the rule --project-name
        // is, and refuses to leave the root the file describes.
        if (defaults.ProjectName is { } savedName && FileNameRules.ContainsReserved(savedName))
        {
            throw new ProjectDefaultsException(
                $"{configPath}: 'Project.Name' must be a name with no path characters.");
        }

        SpecPath ??= defaults.SpecPath;
        ProjectName ??= defaults.ProjectName;
        SplitProjects |= defaults.SplitProjects;
        if (!_containerGiven && defaults.Container is { } savedContainer)
        {
            Container = savedContainer;
        }
        // A saved namespace reaches every emitted file, so it is held to the rule the flag is; a
        // flag that was given has already passed it.
        if (Namespace is null && defaults.Namespace is { } savedNamespace)
        {
            if (!Naming.IsNamespace(savedNamespace))
            {
                throw new ProjectDefaultsException(
                    $"{configPath}: 'Namespaces.Client' must be a dotted C# namespace, for example Acme.Sdk.");
            }

            Namespace = savedNamespace;
        }

        if (ContractsNamespace is null && defaults.ContractsNamespace is { } savedContractsNamespace)
        {
            if (!Naming.IsNamespace(savedContractsNamespace))
            {
                throw new ProjectDefaultsException(
                    $"{configPath}: 'Namespaces.Contracts' must be a dotted C# namespace, " +
                    "for example Acme.Sdk.Models.");
            }

            ContractsNamespace = savedContractsNamespace;
        }

        // A rule file saved in its own key wins over the policy; --model-domains wins over both. A path
        // is read from the folder that holds the answers, like the document they name.
        if (ModelDomains is null && (defaults.ModelDomainsFile ?? defaults.ModelDomains) is { } savedDomains)
        {
            ModelDomains = savedDomains is
                ModelDomainPolicy.Prefix or ModelDomainPolicy.Flat or ModelDomainPolicy.Beside
                    ? savedDomains
                    : Path.IsPathRooted(savedDomains)
                        ? savedDomains
                        : Path.GetFullPath(
                            savedDomains,
                            Path.GetDirectoryName(Path.GetFullPath(configPath))!);
        }
        FallbackModelDomain ??= defaults.FallbackModelDomain;
        if (!_fileSuffixGiven)
        {
            FileSuffix = defaults.FileSuffix ?? FileSuffix;
        }

        PackageVersion ??= defaults.PackageVersion;
        PackageAuthor ??= defaults.PackageAuthor;
        PackageCopyrightHolder ??= defaults.PackageCopyrightHolder;
        PackageUrl ??= defaults.PackageUrl;
        PackageTags ??= defaults.PackageTags;
        PackageLicense ??= defaults.PackageLicense;
        PackageDescription ??= defaults.PackageDescription;
        PackageContractsDescription ??= defaults.PackageContractsDescription;
        PackageApiDescription ??= defaults.PackageApiDescription;
        PackageReadme ??= defaults.PackageReadme;
        PackageIcon ??= defaults.PackageIcon;
    }

    /// <summary>
    /// The conflict a saved answer can introduce after parsing: a file asking for the split layout
    /// beside an explicit contracts directory.
    /// </summary>
    public string? ConflictAfterDefaults() =>
        SplitProjects && ContractsDirectory is not null
            ? "--split-projects names the three projects itself, so no contracts directory can be given."
            : null;

    public GenerationOptions ToOptions(
        string specPath,
        string sdkDirectory,
        string? contractsDirectory,
        string? projectName = null) => new()
        {
            SpecPath = specPath,
            SdkDirectory = sdkDirectory,
            ContractsDirectory = contractsDirectory,
            ValidateAgainstOfficialSchema = ValidateSchema,
            Namespace = Namespace,
            ContractsNamespace = ContractsNamespace,
            ClientClassName = ClientClassName,
            ApiInterfaceName = ApiInterfaceName,
            DiscriminatorAttributeName = DiscriminatorAttributeName,
            ServiceName = ServiceName,
            FallbackBaseUrl = FallbackBaseUrl,
            ModelDomains = ModelDomains,
            FallbackModelDomain = FallbackModelDomain ?? GenerationOptions.DefaultFallbackModelDomain,
            WriteModelDomains = WriteModelDomains,
            WriteModelDomainsBeside = WriteModelDomainsBeside,
            CompactModelDomains = CompactModelDomains,
            StrictModelDomains = StrictModelDomains,
            JsonSchemaDirectory = JsonSchemaDirectory,
            FileSuffix = FileSuffix,
            Scaffold = Scaffold,
            Clean = Clean,
            SplitProjects = SplitProjects,
            Container = Container,
            ProjectName = projectName,
            PackageVersion = PackageVersion ?? GenerationOptions.DefaultPackageVersion,
            PackageAuthor = PackageAuthor ?? GenerationOptions.DefaultPackageAuthor,
            PackageCopyrightHolder = PackageCopyrightHolder ?? GenerationOptions.DefaultPackageCopyrightHolder,
            PackageUrl = PackageUrl ?? GenerationOptions.DefaultPackageUrl,
            PackageTags = PackageTags ?? GenerationOptions.DefaultPackageTags,
            PackageLicense = PackageLicense ?? GenerationOptions.DefaultPackageLicense,
            PackageDescription = PackageDescription,
            PackageContractsDescription = PackageContractsDescription,
            PackageApiDescription = PackageApiDescription,
            PackageReadme = PackageReadme ?? GenerationOptions.DefaultPackageReadme,
            PackageIcon = PackageIcon ?? GenerationOptions.DefaultPackageIcon,
        };

    private ParseOutcome Fail(string message)
    {
        Error = message;
        return ParseOutcome.Invalid;
    }

    private static bool Take(string[] args, ref int index, out string value)
    {
        // An option that follows is a missing value, not a name: "--client --nope" must not
        // declare a class called "--nope", and "--service -h" must not name a product "-h".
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