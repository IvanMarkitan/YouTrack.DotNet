using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Cli;

/// <summary>
/// The answers an <c>init</c> run saves, in a body shaped like a .NET <c>appsettings.json</c>:
/// PascalCase sections, real booleans and strings, and no secrets. A value the file does not carry
/// stays null, so a generate run falls back to the generator's own default for that answer.
/// </summary>
internal sealed record ProjectDefaults
{
    internal const string FileName = "apigen.config";

    private static readonly string[] Sections =
        ["Spec", "Project", "Namespaces", "Generation", "Package"];

    public string? SpecPath { get; init; }

    public string? ProjectName { get; init; }

    public bool SplitProjects { get; init; }

    public string? Namespace { get; init; }

    public string? ContractsNamespace { get; init; }

    public string? ModelDomains { get; init; }

    public string? FallbackModelDomain { get; init; }

    public string? FileSuffix { get; init; }

    public string? PackageVersion { get; init; }

    public string? PackageAuthor { get; init; }

    public string? PackageCopyrightHolder { get; init; }

    public string? PackageUrl { get; init; }

    public string? PackageTags { get; init; }

    public string? PackageLicense { get; init; }

    public string? PackageDescription { get; init; }

    public string? PackageContractsDescription { get; init; }

    public string? PackageApiDescription { get; init; }

    public string? PackageReadme { get; init; }

    public string? PackageIcon { get; init; }

    /// <summary>
    /// Reads <paramref name="path"/>, refusing a malformed body, an unknown key and a value of the
    /// wrong type. Both key names and their sections are exact, so a misspelt answer is a failure
    /// rather than a silently ignored default.
    /// </summary>
    public static ProjectDefaults Read(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ProjectDefaultsException($"{path}: {exception.Message}");
        }

        JsonObject root;
        try
        {
            root = JsonNode.Parse(
                text,
                documentOptions: new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                }) as JsonObject
                ?? throw new ProjectDefaultsException($"{path}: the file must hold an object.");
        }
        catch (JsonException exception)
        {
            throw new ProjectDefaultsException($"{path}: {exception.Message}");
        }

        Guard(path, null, root, Sections);

        var spec = Section(path, root, "Spec", "Path");
        var project = Section(path, root, "Project", "Name", "SplitProjects");
        var namespaces = Section(path, root, "Namespaces", "Client", "Contracts");
        var generation = Section(path, root, "Generation", "ModelDomains", "FallbackModelDomain", "FileSuffix");
        var package = Section(
            path,
            root,
            "Package",
            "Version",
            "Author",
            "CopyrightHolder",
            "Url",
            "Tags",
            "License",
            "Description",
            "ContractsDescription",
            "ApiDescription",
            "Readme",
            "Icon");

        return new ProjectDefaults
        {
            SpecPath = Text(path, "Spec", spec, "Path"),
            ProjectName = Text(path, "Project", project, "Name"),
            SplitProjects = Flag(path, "Project", project, "SplitProjects") ?? false,
            Namespace = Text(path, "Namespaces", namespaces, "Client"),
            ContractsNamespace = Text(path, "Namespaces", namespaces, "Contracts"),
            ModelDomains = Text(path, "Generation", generation, "ModelDomains"),
            FallbackModelDomain = Text(path, "Generation", generation, "FallbackModelDomain"),
            FileSuffix = Text(path, "Generation", generation, "FileSuffix"),
            PackageVersion = Text(path, "Package", package, "Version"),
            PackageAuthor = Text(path, "Package", package, "Author"),
            PackageCopyrightHolder = Text(path, "Package", package, "CopyrightHolder"),
            PackageUrl = Text(path, "Package", package, "Url"),
            PackageTags = Text(path, "Package", package, "Tags"),
            PackageLicense = Text(path, "Package", package, "License"),
            PackageDescription = Text(path, "Package", package, "Description"),
            PackageContractsDescription = Text(path, "Package", package, "ContractsDescription"),
            PackageApiDescription = Text(path, "Package", package, "ApiDescription"),
            PackageReadme = Text(path, "Package", package, "Readme"),
            PackageIcon = Text(path, "Package", package, "Icon"),
        };
    }

    /// <summary>Writes the answers over <paramref name="path"/>, replacing what was there.</summary>
    public void Write(string path)
    {
        var root = new JsonObject();

        var spec = new JsonObject();
        Add(spec, "Path", SpecPath);
        Add(root, "Spec", spec);

        var project = new JsonObject();
        Add(project, "Name", ProjectName);
        project["SplitProjects"] = SplitProjects;
        Add(root, "Project", project);

        var namespaces = new JsonObject();
        Add(namespaces, "Client", Namespace);
        Add(namespaces, "Contracts", ContractsNamespace);
        Add(root, "Namespaces", namespaces);

        var generation = new JsonObject();
        Add(generation, "ModelDomains", ModelDomains);
        Add(generation, "FallbackModelDomain", FallbackModelDomain);
        Add(generation, "FileSuffix", FileSuffix);
        Add(root, "Generation", generation);

        var package = new JsonObject();
        Add(package, "Version", PackageVersion);
        Add(package, "Author", PackageAuthor);
        Add(package, "CopyrightHolder", PackageCopyrightHolder);
        Add(package, "Url", PackageUrl);
        Add(package, "Tags", PackageTags);
        Add(package, "License", PackageLicense);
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

    private static JsonObject? Section(string path, JsonObject root, string name, params string[] keys)
    {
        if (!root.TryGetPropertyValue(name, out var node) || node is null)
        {
            return null;
        }

        if (node is not JsonObject section)
        {
            throw new ProjectDefaultsException($"{path}: '{name}' must be an object.");
        }

        Guard(path, name, section, keys);
        return section;
    }

    private static void Guard(string path, string? section, JsonObject node, string[] keys)
    {
        foreach (var (key, _) in node)
        {
            if (Array.IndexOf(keys, key) >= 0)
            {
                continue;
            }

            var where = section is null ? string.Empty : $" in '{section}'";
            throw new ProjectDefaultsException($"{path}: unknown key '{key}'{where}.");
        }
    }

    private static string? Text(string path, string section, JsonObject? node, string key)
    {
        if (node is null || !node.TryGetPropertyValue(key, out var value) || value is null)
        {
            return null;
        }

        if (value is JsonValue json && json.TryGetValue<string>(out var text))
        {
            return text;
        }

        throw new ProjectDefaultsException($"{path}: '{section}.{key}' must be a string.");
    }

    private static bool? Flag(string path, string section, JsonObject? node, string key)
    {
        if (node is null || !node.TryGetPropertyValue(key, out var value) || value is null)
        {
            return null;
        }

        if (value is JsonValue json && json.TryGetValue<bool>(out var flag))
        {
            return flag;
        }

        throw new ProjectDefaultsException($"{path}: '{section}.{key}' must be true or false.");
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