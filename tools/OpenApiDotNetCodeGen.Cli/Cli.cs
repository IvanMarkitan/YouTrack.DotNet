using System.CommandLine;

namespace OpenApiDotNetCodeGen.Cli;

/// <summary>
/// The command line tree: one root that carries the generate shape — so a run with no verb still
/// generates — and the four verbs as <see cref="Command"/> objects beside it. An option lives on the
/// command it belongs to, a verb's values are read from that command's parse result, and the raw
/// tokens are scanned first for the two things the tree reads differently: a token the tree does not
/// know, and a value option whose value is a positional it would otherwise swallow.
/// </summary>
internal static class Cli
{
    public static System.CommandLine.RootCommand Root { get; } = Build();

    public static System.CommandLine.Command GenerateVerb => Verb("generate");

    public static System.CommandLine.Command InitVerb => Verb("init");

    public static System.CommandLine.Command ValidateVerb => Verb("validate");

    public static System.CommandLine.Command RefreshVerb => Verb("refresh");

    private static System.CommandLine.Command Verb(string name) =>
        Root.Subcommands.Single(command => command.Name == name);

    /// <summary>What a verb's raw tokens say before any value is bound.</summary>
    public static ScanResult Scan(
        string[] args,
        IReadOnlyDictionary<string, (OptionArity Arity, string? Message)> options)
    {
        for (var index = 0; index < args.Length; index++)
        {
            if (args[index] is "-h" or "--help")
            {
                return ScanResult.Help;
            }

            if (!args[index].StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            if (!options.TryGetValue(args[index], out var option))
            {
                return ScanResult.Invalid($"unknown option '{args[index]}'.");
            }

            if (option.Arity == OptionArity.Switch)
            {
                continue;
            }

            if (index + 1 >= args.Length || IsOption(args[index + 1]))
            {
                if (option.Arity == OptionArity.Value)
                {
                    return ScanResult.Invalid(option.Message ?? $"{args[index]} needs a value.");
                }

                continue;
            }

            index++;
        }

        return ScanResult.Valid;
    }

    /// <summary>
    /// Whether the run gave the option. A switch answers a result even when it is absent, with
    /// <see cref="System.CommandLine.Parsing.SymbolResult.Implicit"/> set, so presence is what tells.
    /// </summary>
    public static bool Given(System.CommandLine.ParseResult parse, System.CommandLine.Option option) =>
        parse.GetResult(option) is { Implicit: false };

    /// <summary>The generate shape: the root's own positionals and options, shared with the verb.</summary>
    internal static class GenerateShape
    {
        public static System.CommandLine.Argument<string?> Spec { get; } =
            new("spec") { Arity = ArgumentArity.ZeroOrOne, Description = "The OpenAPI document to generate from." };

        public static System.CommandLine.Argument<string?> SdkDirectory { get; } =
            new("sdk-directory") { Arity = ArgumentArity.ZeroOrOne, Description = "The folder the client is written into." };

        public static System.CommandLine.Argument<string?> ContractsDirectory { get; } =
            new("contracts-directory") { Arity = ArgumentArity.ZeroOrOne, Description = "The folder the models are written into." };

        public static System.CommandLine.Option<bool> ValidateSchema { get; } =
            new("--validate") { Description = "Check the official OpenAPI JSON Schema first." };

        public static System.CommandLine.Option<string> Url { get; } =
            new("--url") { Description = "Download the document from this URL instead of reading a file." };

        public static System.CommandLine.Option<string> RewriteHost { get; } =
            new("--rewrite-host") { Description = "With --url, the host[:port] written into servers[0].url." };

        public static System.CommandLine.Option<string> RedactScopes { get; } =
            new("--redact-scopes") { Description = "With --url, the regex matching security scopes to remove." };

        public static System.CommandLine.Option<string> Namespace { get; } =
            new("--namespace") { Description = "Emitted client namespace." };

        public static System.CommandLine.Option<string> ContractsNamespace { get; } =
            new("--contracts-namespace") { Description = "Emitted model namespace." };

        public static System.CommandLine.Option<string> Client { get; } =
            new("--client") { Description = "Emitted client class." };

        public static System.CommandLine.Option<string> Interface { get; } =
            new("--interface") { Description = "Emitted interface." };

        public static System.CommandLine.Option<string> Service { get; } =
            new("--service") { Description = "Product name used in generated docs." };

        public static System.CommandLine.Option<string> BaseUrl { get; } =
            new("--base-url") { Description = "Base URL used when the document has none." };

        public static System.CommandLine.Option<string> FileSuffix { get; } =
            new("--file-suffix") { Description = "File name tail." };

        public static System.CommandLine.Option<string> ModelDomains { get; } =
            new("--model-domains") { Description = "Model folder policy or rule file." };

        public static System.CommandLine.Option<string> FallbackModelDomain { get; } =
            new("--fallback-model-domain") { Description = "Folder a model no rule matches goes to." };

        public static System.CommandLine.Option<string?> WriteModelDomains { get; } =
            new("--write-model-domains")
            {
                Arity = ArgumentArity.ZeroOrOne,
                Description = "Write the emitted layout as a rule file, beside the document by default.",
            };

        public static System.CommandLine.Option<bool> CompactModelDomains { get; } =
            new("--compact-model-domains") { Description = "With --write-model-domains, write one prefix rule per name run." };

        public static System.CommandLine.Option<bool> StrictModelDomains { get; } =
            new("--strict-model-domains") { Description = "Fail instead of warning when no rule matches a model." };

        public static System.CommandLine.Option<string> JsonSchema { get; } =
            new("--json-schema") { Description = "Write every component as a JSON Schema file under this tree." };

        public static System.CommandLine.Option<bool> Scaffold { get; } =
            new("--scaffold") { Description = "Write the project pair and runtime (the default)." };

        public static System.CommandLine.Option<bool> NoScaffold { get; } =
            new("--no-scaffold") { Description = "Write the generated sources only." };

        public static System.CommandLine.Option<bool> Clean { get; } =
            new("--clean") { Description = "Delete a stale file a previous run wrote (the default)." };

        public static System.CommandLine.Option<bool> NoClean { get; } =
            new("--no-clean") { Description = "Leave stale files in place." };

        public static System.CommandLine.Option<bool> Resilience { get; } =
            new("--resilience")
            {
                Description = "Register the standard resilience pipeline in the scaffolded DI extension.",
            };

        public static System.CommandLine.Option<bool> BufferBinary { get; } =
            new("--buffer-binary")
            {
                Description = "Return a binary response as a byte[] instead of a stream.",
            };

        public static System.CommandLine.Option<bool> SplitProjects { get; } =
            new("--split-projects") { Description = "Write the four dotted projects under one root." };

        public static System.CommandLine.Option<bool> Container { get; } =
            new("--container") { Description = "Write the <name>Api folder that holds the projects (the default)." };

        public static System.CommandLine.Option<bool> NoContainer { get; } =
            new("--no-container") { Description = "Write the projects directly in the root." };

        public static System.CommandLine.Option<string> Output { get; } =
            new("--output") { Description = "Root a run with no sdk directory writes into." };

        public static System.CommandLine.Option<string> ProjectName { get; } =
            new("--project-name") { Description = "Name of the projects and of the <name>Api folder." };

        public static System.CommandLine.Option<string> PackageVersion { get; } =
            new("--package-version") { Description = "Package version." };

        public static System.CommandLine.Option<string> PackageAuthor { get; } =
            new("--package-author") { Description = "Package author." };

        public static System.CommandLine.Option<string> PackageCopyrightHolder { get; } =
            new("--package-copyright-holder") { Description = "Copyright holder." };

        public static System.CommandLine.Option<string> PackageCopyrightYear { get; } =
            new("--package-copyright-year") { Description = "Year of the copyright line." };

        public static System.CommandLine.Option<string> PackageUrl { get; } =
            new("--package-url") { Description = "Project and repository URL." };

        public static System.CommandLine.Option<string> PackageTags { get; } =
            new("--package-tags") { Description = "Package tags." };

        public static System.CommandLine.Option<string> PackageLicense { get; } =
            new("--package-license") { Description = "License expression." };

        public static System.CommandLine.Option<string> PackageDescription { get; } =
            new("--package-description") { Description = "Description of the SDK package." };

        public static System.CommandLine.Option<string> PackageContractsDescription { get; } =
            new("--package-contracts-description") { Description = "Description of the contracts package." };

        public static System.CommandLine.Option<string> PackageApiDescription { get; } =
            new("--package-api-description") { Description = "Description of the Api package of a split run." };

        public static System.CommandLine.Option<string> PackageReadme { get; } =
            new("--package-readme") { Description = "Packed readme, relative to the project." };

        public static System.CommandLine.Option<string> PackageIcon { get; } =
            new("--package-icon") { Description = "Packed icon, relative to the project." };

        /// <summary>Every option and the message a missing value gives.</summary>
        public static IReadOnlyDictionary<string, (OptionArity Arity, string? Message)> Arity { get; } =
            new Dictionary<string, (OptionArity, string?)>(StringComparer.Ordinal)
            {
                ["--validate"] = (OptionArity.Switch, null),
                ["--url"] = (OptionArity.Value, "--url needs an OpenAPI export URL."),
                ["--rewrite-host"] = (OptionArity.Value, "--rewrite-host takes a host[:port], not a URL."),
                ["--redact-scopes"] = (OptionArity.Value, "--redact-scopes needs a regex."),
                ["--namespace"] = (OptionArity.Value, null),
                ["--contracts-namespace"] = (OptionArity.Value, null),
                ["--client"] = (OptionArity.Value, null),
                ["--interface"] = (OptionArity.Value, null),
                ["--service"] = (OptionArity.Value, null),
                ["--base-url"] = (OptionArity.Value, null),
                ["--file-suffix"] = (OptionArity.Value, "--file-suffix needs a value; use \"\" for plain .cs names."),
                ["--model-domains"] =
                    (OptionArity.Value, "--model-domains needs a value: 'flat', 'prefix', 'beside' or a rule file."),
                ["--fallback-model-domain"] = (OptionArity.Value, "--fallback-model-domain needs a folder name."),
                ["--write-model-domains"] = (OptionArity.OptionalValue, null),
                ["--compact-model-domains"] = (OptionArity.Switch, null),
                ["--strict-model-domains"] = (OptionArity.Switch, null),
                ["--json-schema"] = (OptionArity.Value, null),
                ["--scaffold"] = (OptionArity.Switch, null),
                ["--no-scaffold"] = (OptionArity.Switch, null),
                ["--clean"] = (OptionArity.Switch, null),
                ["--no-clean"] = (OptionArity.Switch, null),
                ["--resilience"] = (OptionArity.Switch, null),
                ["--buffer-binary"] = (OptionArity.Switch, null),
                ["--split-projects"] = (OptionArity.Switch, null),
                ["--container"] = (OptionArity.Switch, null),
                ["--no-container"] = (OptionArity.Switch, null),
                ["--output"] = (OptionArity.Value, null),
                ["--project-name"] = (OptionArity.Value, null),
                ["--package-version"] = (OptionArity.Value, null),
                ["--package-author"] = (OptionArity.Value, null),
                ["--package-copyright-holder"] = (OptionArity.Value, null),
                ["--package-copyright-year"] = (OptionArity.Value, null),
                ["--package-url"] = (OptionArity.Value, null),
                ["--package-tags"] = (OptionArity.Value, null),
                ["--package-license"] = (OptionArity.Value, null),
                ["--package-description"] = (OptionArity.Value, null),
                ["--package-contracts-description"] = (OptionArity.Value, null),
                ["--package-api-description"] = (OptionArity.Value, null),
                ["--package-readme"] = (OptionArity.Value, null),
                ["--package-icon"] = (OptionArity.Value, null),
            };
    }

    /// <summary>The init shape: the answers a project's config holds, and the folder to write it in.</summary>
    internal static class InitShape
    {
        public static System.CommandLine.Argument<string?> Directory { get; } =
            new("directory") { Arity = ArgumentArity.ZeroOrOne, Description = "Folder the answers are written into." };

        public static System.CommandLine.Option<bool> Yes { get; } =
            new("--yes") { Description = "Write the defaults without asking a question." };

        public static System.CommandLine.Option<string> Spec { get; } =
            new("--spec") { Description = "The document a generate run starts from." };

        public static System.CommandLine.Option<string> ProjectName { get; } =
            new("--project-name") { Description = "Names the <name>Api folder and its projects." };

        public static System.CommandLine.Option<bool> SplitProjects { get; } =
            new("--split-projects") { Description = "Write the four dotted projects." };

        public static System.CommandLine.Option<bool> NoSplitProjects { get; } =
            new("--no-split-projects") { Description = "Keep the two-tree layout over a saved split answer." };

        public static System.CommandLine.Option<bool> Container { get; } =
            new("--container") { Description = "Write the <name>Api folder that holds the projects." };

        public static System.CommandLine.Option<bool> NoContainer { get; } =
            new("--no-container") { Description = "Write the projects directly in the root." };

        public static System.CommandLine.Option<string> Namespace { get; } =
            new("--namespace") { Description = "Emitted client namespace." };

        public static System.CommandLine.Option<string> ContractsNamespace { get; } =
            new("--contracts-namespace") { Description = "Emitted model namespace." };

        public static System.CommandLine.Option<string> ModelDomains { get; } =
            new("--model-domains") { Description = "Model folder policy or rule file." };

        public static System.CommandLine.Option<string> FallbackModelDomain { get; } =
            new("--fallback-model-domain") { Description = "Folder a model no rule matches goes to." };

        public static System.CommandLine.Option<string> FileSuffix { get; } =
            new("--file-suffix") { Description = "File name tail." };

        public static System.CommandLine.Option<string> PackageVersion { get; } =
            new("--package-version") { Description = "Package version." };

        public static System.CommandLine.Option<string> PackageAuthor { get; } =
            new("--package-author") { Description = "Package author." };

        public static System.CommandLine.Option<string> PackageCopyrightHolder { get; } =
            new("--package-copyright-holder") { Description = "Copyright holder." };

        public static System.CommandLine.Option<string> PackageCopyrightYear { get; } =
            new("--package-copyright-year") { Description = "Year of the copyright line." };

        public static System.CommandLine.Option<string> PackageUrl { get; } =
            new("--package-url") { Description = "Project and repository URL." };

        public static System.CommandLine.Option<string> PackageTags { get; } =
            new("--package-tags") { Description = "Package tags." };

        public static System.CommandLine.Option<string> PackageLicense { get; } =
            new("--package-license") { Description = "License expression." };

        public static System.CommandLine.Option<string> PackageDescription { get; } =
            new("--package-description") { Description = "SDK package description." };

        public static System.CommandLine.Option<string> PackageContractsDescription { get; } =
            new("--package-contracts-description") { Description = "Contracts package description." };

        public static System.CommandLine.Option<string> PackageApiDescription { get; } =
            new("--package-api-description") { Description = "Api package description of a split run." };

        public static System.CommandLine.Option<string> PackageReadme { get; } =
            new("--package-readme") { Description = "Packed readme, relative to the project." };

        public static System.CommandLine.Option<string> PackageIcon { get; } =
            new("--package-icon") { Description = "Packed icon, relative to the project." };

        public static IReadOnlyDictionary<string, (OptionArity Arity, string? Message)> Arity { get; } =
            new Dictionary<string, (OptionArity, string?)>(StringComparer.Ordinal)
            {
                ["--yes"] = (OptionArity.Switch, null),
                ["--spec"] = (OptionArity.Value, "--spec needs a document path."),
                ["--project-name"] = (OptionArity.Value, "--project-name needs a name."),
                ["--split-projects"] = (OptionArity.Switch, null),
                ["--no-split-projects"] = (OptionArity.Switch, null),
                ["--container"] = (OptionArity.Switch, null),
                ["--no-container"] = (OptionArity.Switch, null),
                ["--namespace"] = (OptionArity.Value, null),
                ["--contracts-namespace"] = (OptionArity.Value, null),
                ["--model-domains"] =
                    (OptionArity.Value, "--model-domains needs a value: 'prefix', 'flat', 'beside' or a rule file."),
                ["--fallback-model-domain"] =
                    (OptionArity.Value, "--fallback-model-domain needs a folder name with no path characters."),
                ["--file-suffix"] = (OptionArity.Value, "--file-suffix needs a value; use \"\" for plain .cs names."),
                ["--package-version"] = (OptionArity.Value, null),
                ["--package-author"] = (OptionArity.Value, null),
                ["--package-copyright-holder"] = (OptionArity.Value, null),
                ["--package-copyright-year"] = (OptionArity.Value, null),
                ["--package-url"] = (OptionArity.Value, null),
                ["--package-tags"] = (OptionArity.Value, "--package-tags needs a value; use \"\" for no shared tags."),
                ["--package-license"] = (OptionArity.Value, "--package-license needs a value; use \"\" for no license."),
                ["--package-description"] = (OptionArity.Value, null),
                ["--package-contracts-description"] = (OptionArity.Value, null),
                ["--package-api-description"] = (OptionArity.Value, null),
                ["--package-readme"] = (OptionArity.Value, "--package-readme needs a value; use \"\" to pack no readme."),
                ["--package-icon"] = (OptionArity.Value, "--package-icon needs a value; use \"\" to pack no icon."),
            };

        /// <summary>Every option the verb reads, in declaration order.</summary>
        public static IReadOnlyList<System.CommandLine.Option> All { get; } =
        [
            Yes, Spec, ProjectName, SplitProjects, NoSplitProjects, Container, NoContainer, Namespace,
            ContractsNamespace, ModelDomains, FallbackModelDomain, FileSuffix, PackageVersion, PackageAuthor,
            PackageCopyrightHolder, PackageCopyrightYear, PackageUrl, PackageTags, PackageLicense, PackageDescription,
            PackageContractsDescription, PackageApiDescription, PackageReadme, PackageIcon,
        ];
    }

    /// <summary>The validate shape: the one document to check.</summary>
    internal static class ValidateShape
    {
        public static System.CommandLine.Argument<string?> Document { get; } =
            new("document") { Arity = ArgumentArity.ZeroOrOne, Description = "The document to validate." };
    }

    /// <summary>The refresh shape: where the export comes from and where the patched copy lands.</summary>
    internal static class RefreshShape
    {
        public static System.CommandLine.Option<string> Url { get; } =
            new("--url") { Description = "OpenAPI export URL (default: the OPENAPI_URL variable)." };

        public static System.CommandLine.Option<string> Specs { get; } =
            new("--specs") { Description = "Destination directory (default: specs)." };

        public static System.CommandLine.Option<string> RewriteHost { get; } =
            new("--rewrite-host") { Description = "host[:port] written into servers[0].url." };

        public static System.CommandLine.Option<string> RedactScopes { get; } =
            new("--redact-scopes") { Description = "Regex matching security scopes to remove." };

        public static IReadOnlyDictionary<string, (OptionArity Arity, string? Message)> Arity { get; } =
            new Dictionary<string, (OptionArity, string?)>(StringComparer.Ordinal)
            {
                ["--url"] = (OptionArity.Value, null),
                ["--specs"] = (OptionArity.Value, null),
                ["--rewrite-host"] = (OptionArity.Value, null),
                ["--redact-scopes"] = (OptionArity.Value, null),
            };
    }

    /// <summary>
    /// Reads the verb <paramref name="args"/> names, and hands the tokens after it to that verb. A
    /// bare run is the generate verb, and <c>-h</c> or <c>--help</c> prints the help of the command
    /// the parser reached, so a verb answers with its own block and the root with the whole usage.
    /// </summary>
    public static Invocation Invoke(string[] args, TextWriter output)
    {
        var parse = Root.Parse(args);
        var name = parse.CommandResult.Command.Name;
        var verb = name is "generate" or "init" or "validate" or "refresh" ? name : "generate";

        if (parse.Action is System.CommandLine.Help.HelpAction)
        {
            output.WriteLine(Usage.For(verb == name ? name : "root"));
            return new Invocation("help", [], 0);
        }

        return verb == name
            ? new Invocation(verb, args[1..], null)
            : new Invocation(verb, args, null);
    }

    private static RootCommand Build()
    {
        var root = new System.CommandLine.RootCommand("Generate a typed C# client from an OpenAPI document.");
        var generate = new System.CommandLine.Command("generate", "Generate a typed C# client from an OpenAPI document.");
        var init = new System.CommandLine.Command("init", "Answer a project's questions into apigen.config.json.");
        var validate = new System.CommandLine.Command("validate", "Report whether a document conforms to the official schema.");
        var refresh = new System.CommandLine.Command("refresh", "Download an OpenAPI export, patch it and write it under specs/.");

        foreach (var argument in new[] { GenerateShape.Spec, GenerateShape.SdkDirectory, GenerateShape.ContractsDirectory })
        {
            root.Add(argument);
            generate.Add(argument);
        }

        System.CommandLine.Option[] generateOptions =
        [
            GenerateShape.ValidateSchema, GenerateShape.Url, GenerateShape.RewriteHost, GenerateShape.RedactScopes,
            GenerateShape.Namespace, GenerateShape.ContractsNamespace, GenerateShape.Client,
            GenerateShape.Interface, GenerateShape.Service, GenerateShape.BaseUrl, GenerateShape.FileSuffix, GenerateShape.ModelDomains,
            GenerateShape.FallbackModelDomain, GenerateShape.WriteModelDomains, GenerateShape.CompactModelDomains,
            GenerateShape.StrictModelDomains, GenerateShape.JsonSchema, GenerateShape.Scaffold, GenerateShape.NoScaffold,
            GenerateShape.Clean, GenerateShape.NoClean, GenerateShape.Resilience, GenerateShape.BufferBinary, GenerateShape.SplitProjects, GenerateShape.Container, GenerateShape.NoContainer,
            GenerateShape.Output, GenerateShape.ProjectName, GenerateShape.PackageVersion, GenerateShape.PackageAuthor,
            GenerateShape.PackageCopyrightHolder, GenerateShape.PackageCopyrightYear, GenerateShape.PackageUrl, GenerateShape.PackageTags, GenerateShape.PackageLicense,
            GenerateShape.PackageDescription, GenerateShape.PackageContractsDescription, GenerateShape.PackageApiDescription,
            GenerateShape.PackageReadme, GenerateShape.PackageIcon,
        ];

        foreach (var option in generateOptions)
        {
            root.Add(option);
            generate.Add(option);
        }

        init.Add(InitShape.Directory);
        foreach (var option in InitShape.All)
        {
            init.Add(option);
        }

        validate.Add(ValidateShape.Document);
        refresh.Add(RefreshShape.Url);
        refresh.Add(RefreshShape.Specs);
        refresh.Add(RefreshShape.RewriteHost);
        refresh.Add(RefreshShape.RedactScopes);

        root.Add(generate);
        root.Add(init);
        root.Add(validate);
        root.Add(refresh);

        // A command with no action is an incomplete invocation, and the parser refuses it before the
        // program can dispatch. The action returns the success code; the verb itself runs by name,
        // which is what keeps the writers a caller (or a test) passes in.
        foreach (var command in new System.CommandLine.Command[] { root, generate, init, validate, refresh })
        {
            command.SetAction(_ => 0);
        }

        return root;
    }

    private static bool IsOption(string token) =>
        token.StartsWith("--", StringComparison.Ordinal) || token == "-h";
}

/// <summary>Whether an option takes no value, a value, or a value only when the next token is one.</summary>
internal enum OptionArity
{
    Switch,
    Value,
    OptionalValue,
}

/// <summary>The verb a run names, the tokens it carries, and the exit code a handled invocation has.</summary>
internal sealed record Invocation(string Command, string[] Arguments, int? ExitCode);