using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;

namespace OpenApiDotNetCodeGen.Cli;

/// <summary>
/// The answers an <c>init</c> run saves, in a body shaped like a .NET <c>appsettings.json</c>:
/// PascalCase sections, real booleans and strings, and no secrets. A value the file does not carry
/// stays null, so a generate run falls back to the generator's own default for that answer.
/// </summary>
internal sealed record ProjectDefaults
{
    internal const string FileName = "apigen.config.json";

    /// <summary>The schema <c>init</c> writes beside the answers, so an editor checks them.</summary>
    internal const string SchemaFileName = "apigen.schema.json";

    /// <summary>The value <see cref="Write"/> puts under <c>$schema</c>.</summary>
    internal const string SchemaReference = "./" + SchemaFileName;

    private const string SchemaResource = "OpenApiDotNetCodeGen.Cli." + SchemaFileName;

    /// <summary>The name <c>init</c> wrote before 2026-12-05, still read when no <see cref="FileName"/> sits beside it.</summary>
    internal const string PreviousFileName = "apigen.json";

    /// <summary>The name <c>init</c> wrote before 2026-12-04, still read when neither newer name sits beside it.</summary>
    internal const string LegacyFileName = "apigen.config";

    private static readonly string[] Sections =
        ["Spec", "Project", "Namespaces", "Generation", "Package"];

    // The flattened keys the file may hold. Configuration reads a saved answer back by its
    // "Section:Key" path, so every other path is a misspelt answer rather than a default. The
    // schema reference is not an answer, but it is a key the file may carry.
    internal static readonly string[] Keys =
    [
        "$schema",
        "Spec:Path",
        "Project:Name",
        "Project:SplitProjects",
        "Project:Container",
        "Namespaces:Client",
        "Namespaces:Contracts",
        "Generation:ModelDomains",
        "Generation:ModelDomainsFile",
        "Generation:FallbackModelDomain",
        "Generation:FileSuffix",
        "Package:Version",
        "Package:Author",
        "Package:CopyrightHolder",
        "Package:CopyrightYear",
        "Package:Url",
        "Package:Tags",
        "Package:License",
        "Package:Description",
        "Package:ContractsDescription",
        "Package:ApiDescription",
        "Package:Readme",
        "Package:Icon",
    ];

    public string? SpecPath { get; init; }

    public string? ProjectName { get; init; }

    public bool SplitProjects { get; init; }

    /// <summary>
    /// Whether the projects sit in a <c>&lt;name&gt;Api</c> folder; null when the file does not say,
    /// so the generator's own default applies.
    /// </summary>
    public bool? Container { get; init; }

    public string? Namespace { get; init; }

    public string? ContractsNamespace { get; init; }

    public string? ModelDomains { get; init; }

    /// <summary>
    /// A rule file named instead of a policy; it wins over <see cref="ModelDomains"/>. Kept apart so
    /// the policy answer stays the closed set the schema completes and checks.
    /// </summary>
    public string? ModelDomainsFile { get; init; }

    public string? FallbackModelDomain { get; init; }

    public string? FileSuffix { get; init; }

    public string? PackageVersion { get; init; }

    public string? PackageAuthor { get; init; }

    public string? PackageCopyrightHolder { get; init; }

    public string? PackageCopyrightYear { get; init; }

    public string? PackageUrl { get; init; }

    public string? PackageTags { get; init; }

    public string? PackageLicense { get; init; }

    public string? PackageDescription { get; init; }

    public string? PackageContractsDescription { get; init; }

    public string? PackageApiDescription { get; init; }

    public string? PackageReadme { get; init; }

    public string? PackageIcon { get; init; }

    /// <summary>
    /// The answers a run in <paramref name="root"/> should read: <c>apigen.config.json</c>, the
    /// <c>apigen.json</c> a folder carried before the 2026-12-05 rename, or the older
    /// <c>apigen.config</c> from before 2026-12-04; null when the folder has none. A folder holding
    /// several reads the newest.
    /// </summary>
    public static string? Find(string root)
    {
        GuardFolder(root);

        foreach (var name in new[] { FileName, PreviousFileName, LegacyFileName })
        {
            var path = Path.Combine(root, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads <paramref name="path"/> the way a .NET <c>appsettings.json</c> is read, through the
    /// configuration JSON provider. A malformed body, an unknown key and a
    /// <c>Project.SplitProjects</c> or <c>Project.Container</c> that is not a boolean are refused by
    /// naming the file, so a misspelt answer is a failure rather than a silently ignored default.
    /// </summary>
    public static ProjectDefaults Read(string path)
    {
        GuardFile(path);

        var full = Path.GetFullPath(path);
        IConfigurationRoot configuration;
        try
        {
            configuration = new ConfigurationBuilder()
                .AddJsonFile(full, optional: false)
                .Build();
        }
        catch (Exception exception) when (exception is
                   IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        {
            // The provider wraps a parse failure twice, so the innermost message is the one naming
            // the offending line rather than the generic "failed to load" line.
            throw new ProjectDefaultsException($"{full}: {Innermost(exception).Message}");
        }

        Guard(full, configuration);

        return new ProjectDefaults
        {
            SpecPath = configuration["Spec:Path"],
            ProjectName = configuration["Project:Name"],
            SplitProjects = Flag(full, configuration, "Project:SplitProjects") ?? false,
            Container = Flag(full, configuration, "Project:Container"),
            Namespace = configuration["Namespaces:Client"],
            ContractsNamespace = configuration["Namespaces:Contracts"],
            ModelDomains = configuration["Generation:ModelDomains"],
            ModelDomainsFile = configuration["Generation:ModelDomainsFile"],
            FallbackModelDomain = configuration["Generation:FallbackModelDomain"],
            FileSuffix = configuration["Generation:FileSuffix"],
            PackageVersion = configuration["Package:Version"],
            PackageAuthor = configuration["Package:Author"],
            PackageCopyrightHolder = configuration["Package:CopyrightHolder"],
            PackageCopyrightYear = configuration["Package:CopyrightYear"],
            PackageUrl = configuration["Package:Url"],
            PackageTags = configuration["Package:Tags"],
            PackageLicense = configuration["Package:License"],
            PackageDescription = configuration["Package:Description"],
            PackageContractsDescription = configuration["Package:ContractsDescription"],
            PackageApiDescription = configuration["Package:ApiDescription"],
            PackageReadme = configuration["Package:Readme"],
            PackageIcon = configuration["Package:Icon"],
        };
    }

    /// <summary>Writes the answers over <paramref name="path"/>, replacing what was there.</summary>
    public void Write(string path)
    {
        GuardFile(path);

        var root = new JsonObject { ["$schema"] = SchemaReference };

        var spec = new JsonObject();
        Add(spec, "Path", SpecPath);
        Add(root, "Spec", spec);

        var project = new JsonObject();
        Add(project, "Name", ProjectName);
        project["SplitProjects"] = SplitProjects;
        if (Container is { } container)
        {
            project["Container"] = container;
        }

        Add(root, "Project", project);

        var namespaces = new JsonObject();
        Add(namespaces, "Client", Namespace);
        Add(namespaces, "Contracts", ContractsNamespace);
        Add(root, "Namespaces", namespaces);

        var generation = new JsonObject();
        var domains = ModelDomains;
        var domainsFile = ModelDomainsFile;

        // An answer naming a rule file rather than one of the three policies moves to its own key,
        // so the policy key stays the closed set the schema completes and checks.
        if (domains is not null &&
            domains is not (ModelDomainPolicy.Prefix or ModelDomainPolicy.Flat or ModelDomainPolicy.Beside))
        {
            domainsFile = domains;
            domains = null;
        }

        Add(generation, "ModelDomains", domains);
        Add(generation, "ModelDomainsFile", domainsFile);
        Add(generation, "FallbackModelDomain", FallbackModelDomain);
        Add(generation, "FileSuffix", FileSuffix);
        Add(root, "Generation", generation);

        var package = new JsonObject();
        Add(package, "Version", PackageVersion);
        Add(package, "Author", PackageAuthor);
        Add(package, "CopyrightHolder", PackageCopyrightHolder);
        Add(package, "CopyrightYear", PackageCopyrightYear);
        Add(package, "Url", PackageUrl);
        Add(package, "Tags", PackageTags);
        // An empty answer means no license, so the key is left out rather than written blank.
        Add(package, "License", string.IsNullOrEmpty(PackageLicense) ? null : PackageLicense);
        Add(package, "Description", PackageDescription);
        Add(package, "ContractsDescription", PackageContractsDescription);
        Add(package, "ApiDescription", PackageApiDescription);
        Add(package, "Readme", PackageReadme);
        Add(package, "Icon", PackageIcon);
        Add(root, "Package", package);

        var text = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
            .ReplaceLineEndings();
        File.WriteAllText(path, text + Environment.NewLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>
    /// Writes the schema beside the answers, replacing an older copy: the file describes the keys
    /// this build accepts, so keeping a stale one would describe a shape the reader no longer has.
    /// </summary>
    internal static string WriteSchema(string directory)
    {
        var path = Path.Combine(directory, SchemaFileName);
        File.WriteAllText(
            path,
            SchemaText().ReplaceLineEndings() + Environment.NewLine,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    /// <summary>The schema this build carries, embedded from <c>apigen.schema.json</c> beside the project.</summary>
    internal static string SchemaText()
    {
        using var stream = typeof(ProjectDefaults).Assembly.GetManifestResourceStream(SchemaResource)
            ?? throw new InvalidOperationException(
                $"the embedded {SchemaFileName} is missing from this build.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// A folder a project is looked up in. A blank one would read the process's own working folder,
    /// which is never the project the caller meant, so it is refused here instead.
    /// </summary>
    private static void GuardFolder(string root)
    {
        if (root is null)
        {
            throw new ArgumentNullException(nameof(root));
        }

        if (string.IsNullOrWhiteSpace(root))
        {
            throw new ArgumentException("a project folder is required.", nameof(root));
        }
    }

    /// <summary>The file a project's answers are read from or written to; a blank one names no file.</summary>
    private static void GuardFile(string path)
    {
        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("a config file path is required.", nameof(path));
        }
    }

    private static Exception Innermost(Exception exception)
    {
        while (exception.InnerException is { } inner)
        {
            exception = inner;
        }

        return exception;
    }

    private static void Guard(string path, IConfigurationRoot configuration)
    {
        foreach (var (key, value) in configuration.AsEnumerable())
        {
            if (value is null || Array.IndexOf(Keys, key) >= 0)
            {
                continue;
            }

            if (Array.IndexOf(Sections, key) >= 0)
            {
                throw new ProjectDefaultsException($"{path}: '{key}' must be an object.");
            }

            var colon = key.LastIndexOf(':');
            var where = colon < 0 ? string.Empty : $" in '{key[..colon]}'";
            throw new ProjectDefaultsException(
                $"{path}: unknown key '{(colon < 0 ? key : key[(colon + 1)..])}'{where}.");
        }
    }

    private static bool? Flag(string path, IConfiguration configuration, string key)
    {
        try
        {
            return configuration.GetValue<bool?>(key);
        }
        catch (InvalidOperationException)
        {
            throw new ProjectDefaultsException($"{path}: '{key}' must be true or false.");
        }
    }

    private static void Add(JsonObject section, string key, string? value)
    {
        if (value is not null)
        {
            section[key] = value;
        }
    }

    private static void Add(JsonObject root, string name, JsonObject section)
    {
        if (section.Count > 0)
        {
            root[name] = section;
        }
    }
}

/// <summary>An <c>apigen.config</c> that cannot be read, or whose body is not the expected shape.</summary>
internal sealed class ProjectDefaultsException(string message) : Exception(message);