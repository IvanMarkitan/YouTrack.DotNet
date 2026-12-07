using System.CommandLine;
using System.CommandLine.Parsing;

namespace OpenApiDotNetCodeGen.Cli;

internal enum ParseOutcome
{
    Valid,
    Help,
    Invalid,
}

/// <summary>
/// What a verb's raw tokens say before any value is bound, and the one sentence an invalid run
/// reports. A help or a valid scan carries no sentence, so the two answers cannot disagree.
/// </summary>
internal sealed record ScanResult(ParseOutcome Outcome, string? Error)
{
    public static ScanResult Valid { get; } = new(ParseOutcome.Valid, null);

    public static ScanResult Help { get; } = new(ParseOutcome.Help, null);

    public static ScanResult Invalid(string error) => new(ParseOutcome.Invalid, error);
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

    /// <summary>The export a <c>--url</c> run downloads, patches and generates from.</summary>
    public string? Url { get; private set; }

    public string? RewriteHost { get; private set; }

    public string? RedactScopes { get; private set; }

    public string? Namespace { get; private set; }

    public string? ContractsNamespace { get; private set; }

    public string? ClientClassName { get; private set; }

    public string? ApiInterfaceName { get; private set; }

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

    public bool Resilience { get; private set; }

    public bool BufferBinaryResponses { get; private set; }

    public bool SplitProjects { get; private set; }

    public bool Container { get; private set; } = true;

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

    // An empty suffix is the default too, so the run has to remember whether --file-suffix was given
    // before a saved answer may fill it.
    private bool _fileSuffixGiven;

    // A container is the default too, so --container and --no-container are remembered the same way.
    private bool _containerGiven;

    public ParseOutcome Parse(string[] args)
    {
        // The tree reads the shape; the scan reads the two things it cannot: a token no verb knows,
        // and a value option whose value is really the next option, or a positional it would swallow.
        var scan = Cli.Scan(args, Cli.GenerateShape.Arity);
        if (scan.Outcome != ParseOutcome.Valid)
        {
            return scan.Outcome == ParseOutcome.Help ? ParseOutcome.Help : Fail(scan.Error!);
        }

        var parse = Cli.Root.Parse(args);
        if (parse.Errors.Count > 0)
        {
            return Fail(
                parse.UnmatchedTokens.Count > 0
                    ? "expected <openapi.json|yaml> [sdk-directory] [contracts-directory]."
                    : parse.Errors[0].Message);
        }

        Bind(parse);
        return Check();
    }

    /// <summary>Reads every value the tree bound, leaving the documented default where the run gave none.</summary>
    private void Bind(ParseResult parse)
    {
        SpecPath = parse.GetValue(Cli.GenerateShape.Spec);
        SdkDirectory = parse.GetValue(Cli.GenerateShape.SdkDirectory);
        ContractsDirectory = parse.GetValue(Cli.GenerateShape.ContractsDirectory);
        ValidateSchema = parse.GetValue(Cli.GenerateShape.ValidateSchema);
        Url = parse.GetValue(Cli.GenerateShape.Url);
        RewriteHost = parse.GetValue(Cli.GenerateShape.RewriteHost);
        RedactScopes = parse.GetValue(Cli.GenerateShape.RedactScopes);
        Namespace = parse.GetValue(Cli.GenerateShape.Namespace);
        ContractsNamespace = parse.GetValue(Cli.GenerateShape.ContractsNamespace);
        ClientClassName = parse.GetValue(Cli.GenerateShape.Client);
        ApiInterfaceName = parse.GetValue(Cli.GenerateShape.Interface);
        ServiceName = parse.GetValue(Cli.GenerateShape.Service);
        FallbackBaseUrl = parse.GetValue(Cli.GenerateShape.BaseUrl);
        ModelDomains = parse.GetValue(Cli.GenerateShape.ModelDomains);
        FallbackModelDomain = parse.GetValue(Cli.GenerateShape.FallbackModelDomain);
        CompactModelDomains = parse.GetValue(Cli.GenerateShape.CompactModelDomains);
        StrictModelDomains = parse.GetValue(Cli.GenerateShape.StrictModelDomains);
        JsonSchemaDirectory = parse.GetValue(Cli.GenerateShape.JsonSchema);
        SplitProjects = parse.GetValue(Cli.GenerateShape.SplitProjects);
        Resilience = parse.GetValue(Cli.GenerateShape.Resilience);
        BufferBinaryResponses = parse.GetValue(Cli.GenerateShape.BufferBinary);
        OutputDirectory = parse.GetValue(Cli.GenerateShape.Output);
        ProjectName = parse.GetValue(Cli.GenerateShape.ProjectName);
        PackageVersion = parse.GetValue(Cli.GenerateShape.PackageVersion);
        PackageAuthor = parse.GetValue(Cli.GenerateShape.PackageAuthor);
        PackageCopyrightHolder = parse.GetValue(Cli.GenerateShape.PackageCopyrightHolder);
        PackageCopyrightYear = parse.GetValue(Cli.GenerateShape.PackageCopyrightYear);
        PackageUrl = parse.GetValue(Cli.GenerateShape.PackageUrl);
        PackageTags = parse.GetValue(Cli.GenerateShape.PackageTags);
        PackageLicense = parse.GetValue(Cli.GenerateShape.PackageLicense);
        PackageDescription = parse.GetValue(Cli.GenerateShape.PackageDescription);
        PackageContractsDescription = parse.GetValue(Cli.GenerateShape.PackageContractsDescription);
        PackageApiDescription = parse.GetValue(Cli.GenerateShape.PackageApiDescription);
        PackageReadme = parse.GetValue(Cli.GenerateShape.PackageReadme);
        PackageIcon = parse.GetValue(Cli.GenerateShape.PackageIcon);

        // A switch that is absent is false, so its opposite is the default the run starts from.
        Scaffold = !parse.GetValue(Cli.GenerateShape.NoScaffold);
        Clean = !parse.GetValue(Cli.GenerateShape.NoClean);
        Container = !parse.GetValue(Cli.GenerateShape.NoContainer);

        // An empty suffix and a container are the defaults too, so the run remembers which flags were
        // given before a saved answer may fill them.
        _fileSuffixGiven = parse.GetResult(Cli.GenerateShape.FileSuffix) is not null;
        _containerGiven =
            Cli.Given(parse, Cli.GenerateShape.Container) ||
            Cli.Given(parse, Cli.GenerateShape.NoContainer);
        FileSuffix = parse.GetValue(Cli.GenerateShape.FileSuffix) ?? GenerationOptions.DefaultFileSuffix;

        // No value names the file beside the document; a blank one is refused below.
        if (parse.GetResult(Cli.GenerateShape.WriteModelDomains) is not null)
        {
            var written = parse.GetValue(Cli.GenerateShape.WriteModelDomains);
            if (written is null)
            {
                WriteModelDomainsBeside = true;
            }
            else
            {
                WriteModelDomains = written;
            }
        }
    }

    /// <summary>The questions the bound answers raise: what a shape cannot state on its own.</summary>
    private ParseOutcome Check()
    {
        if (WriteModelDomains is not null && string.IsNullOrWhiteSpace(WriteModelDomains))
        {
            return Fail("--write-model-domains needs a file path.");
        }

        // A --url run downloads the document the positional would name, so it takes one or the other.
        if (Url is not null)
        {
            if (string.IsNullOrWhiteSpace(Url))
            {
                return Fail("--url must be an OpenAPI export URL, not whitespace.");
            }

            if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return Fail("--url must be an absolute http or https URL.");
            }

            if (SpecPath is not null)
            {
                return Fail("--url names the document to fetch, so no document path can be given with it.");
            }
        }
        else if (RewriteHost is not null)
        {
            return Fail("--rewrite-host applies to a --url run, which is the run that downloads.");
        }
        else if (RedactScopes is not null)
        {
            return Fail("--redact-scopes applies to a --url run, which is the run that downloads.");
        }

        if (RewriteHost is not null &&
            (RewriteHost.Contains("://", StringComparison.Ordinal) ||
             RewriteHost.Contains('/') ||
             RewriteHost.Contains('\\') ||
             string.IsNullOrWhiteSpace(RewriteHost)))
        {
            return Fail("--rewrite-host takes a host[:port], not a URL.");
        }

        // Path.GetFullPath rejects an empty or blank value with an ArgumentException, so a path is
        // refused here where every other bad argument is.
        if (SpecPath is not null && string.IsNullOrWhiteSpace(SpecPath) ||
            SdkDirectory is not null && string.IsNullOrWhiteSpace(SdkDirectory) ||
            ContractsDirectory is not null && string.IsNullOrWhiteSpace(ContractsDirectory))
        {
            return Fail("the spec, sdk and contracts paths must not be empty or whitespace.");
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

        if (ClientClassName is not null && !Naming.IsIdentifier(ClientClassName))
        {
            return Fail("--client must be a C# identifier, for example AcmeClient.");
        }

        if (ApiInterfaceName is not null && !Naming.IsIdentifier(ApiInterfaceName))
        {
            return Fail("--interface must be a C# identifier, for example IAcmeApi.");
        }

        if (ServiceName is not null && string.IsNullOrWhiteSpace(ServiceName))
        {
            return Fail("--service must not be empty or whitespace.");
        }

        if (FallbackBaseUrl is not null && string.IsNullOrWhiteSpace(FallbackBaseUrl))
        {
            return Fail("--base-url must not be empty or whitespace.");
        }

        if (FallbackModelDomain is not null && string.IsNullOrWhiteSpace(FallbackModelDomain))
        {
            return Fail("--fallback-model-domain needs a folder name.");
        }

        if (JsonSchemaDirectory is not null && string.IsNullOrWhiteSpace(JsonSchemaDirectory))
        {
            return Fail("--json-schema needs a directory.");
        }

        if (OutputDirectory is not null && string.IsNullOrWhiteSpace(OutputDirectory))
        {
            return Fail("--output must not be empty or whitespace.");
        }

        if (ProjectName is not null)
        {
            if (string.IsNullOrWhiteSpace(ProjectName))
            {
                return Fail("--project-name must not be empty or whitespace.");
            }

            if (FileNameRules.ContainsReserved(ProjectName))
            {
                return Fail("--project-name must be a name with no path characters.");
            }
        }

        if (FileSuffix.Length > 0 &&
            (FileSuffix[0] != '.' ||
             FileSuffix.Length == 1 ||
             FileNameRules.ContainsReserved(FileSuffix)))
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

        if (PackageCopyrightYear is not null &&
            (PackageCopyrightYear.Length != 4 || !PackageCopyrightYear.All(char.IsAsciiDigit)))
        {
            return Fail("--package-copyright-year must be a four-digit year.");
        }

        // An empty URL is the documented way to leave the property out, so only a blank one is refused.
        if (PackageUrl is { Length: > 0 } url && string.IsNullOrWhiteSpace(url))
        {
            return Fail("--package-url must be empty or a URL, not whitespace.");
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

        // A --url run fetches its own document, so the saved one is not a document this run lacks.
        if (Url is null)
        {
            SpecPath ??= defaults.SpecPath;
        }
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
        PackageCopyrightYear ??= defaults.PackageCopyrightYear;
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
            Resilience = Resilience,
            BufferBinaryResponses = BufferBinaryResponses,
            SplitProjects = SplitProjects,
            Container = Container,
            ProjectName = projectName,
            PackageVersion = PackageVersion ?? GenerationOptions.DefaultPackageVersion,
            PackageAuthor = PackageAuthor ?? GenerationOptions.DefaultPackageAuthor,
            PackageCopyrightHolder = PackageCopyrightHolder ?? GenerationOptions.DefaultPackageCopyrightHolder,
            PackageCopyrightYear = PackageCopyrightYear ?? GenerationOptions.DefaultPackageCopyrightYear,
            PackageUrl = Option<string>.From(PackageUrl),
            PackageTags = Option<string>.From(PackageTags),
            PackageLicense = Option<string>.From(PackageLicense),
            PackageDescription = PackageDescription,
            PackageContractsDescription = PackageContractsDescription,
            PackageApiDescription = PackageApiDescription,
            PackageReadme = Option<string>.From(PackageReadme),
            PackageIcon = Option<string>.From(PackageIcon),
        };

    private static bool Blank(string? value) => value is not null && string.IsNullOrWhiteSpace(value);

    private ParseOutcome Fail(string message)
    {
        Error = message;
        return ParseOutcome.Invalid;
    }
}
