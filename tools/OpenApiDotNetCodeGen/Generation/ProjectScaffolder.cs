using System.Globalization;
using System.Text;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Writes the project files a generated tree needs but the emitters never produce: the two csproj
/// files, their solution, the HTTP runtime, the serializer options and the discriminator attribute.
/// Package values the author did not supply stay placeholders or are left out. Existing files are
/// kept, so a second run never overwrites hand edits.
/// </summary>
internal static class ProjectScaffolder
{
    /// <summary>The framework the generated projects target, matching the generator's own.</summary>
    private const string TargetFramework = "net10.0";

    /// <summary>
    /// Adds the missing scaffold files under <paramref name="sdkDirectory"/> and
    /// <paramref name="contractsDirectory"/>; reports what it wrote and what it kept, and returns the
    /// path of the solution that lists them. <paramref name="produced"/> collects every path the
    /// pass targets and <paramref name="owned"/> the hash of each file it writes or finds already
    /// holding exactly those bytes, so a later run can tell its own output from the author's edits.
    /// </summary>
    public static string Write(
        CodeGenSettings settings,
        GenerationOptions options,
        string sdkDirectory,
        string? apiDirectory,
        string contractsDirectory,
        string? consumerDirectory,
        string baseUrl,
        List<string> written,
        List<string> kept,
        List<string> produced,
        List<(string Path, string Sha256)> owned,
        List<string> warnings,
        string? solutionName = null)
    {
        var sdkProject = Path.GetFileName(Path.TrimEndingDirectorySeparator(sdkDirectory));
        var contractsProject = Path.GetFileName(Path.TrimEndingDirectorySeparator(contractsDirectory));
        var apiProject = apiDirectory is null
            ? null
            : Path.GetFileName(Path.TrimEndingDirectorySeparator(apiDirectory));
        var package = PackageBlock.From(options, sdkProject, apiProject, contractsProject);

        // The checked-in runtime files carry no trailing newline while the csproj files do, so the
        // scaffolded copies match them byte for byte and a regeneration leaves no git diff. Project
        // files indent by two spaces and every file ends its lines with CRLF, the conventions
        // .editorconfig sets for csproj, slnx and C#; a repository that declares others reformats
        // what the scaffold lays down rather than the other way round.
        var files = new List<(string Path, string Text, bool EndsWithNewline)>
        {
            (
                Path.Combine(contractsDirectory, contractsProject + ".csproj"),
                ProjectFile(
                    contractsProject,
                    settings.ContractsNamespace,
                    package.ContractsDescription,
                    package.TaggedWith("contracts;models"),
                    referencedProjects: [],
                    http: false,
                    package),
                true),
            (
                Path.Combine(contractsDirectory, settings.DiscriminatorAttributeName + "Attribute.cs"),
                Fill(Attribute, settings, sdkProject, contractsProject),
                false),
        };

        if (apiProject is not null)
        {
            // The interfaces and endpoint constants name the models, so Api references Contracts and
            // the client project references both.
            files.Add((
                Path.Combine(apiDirectory!, apiProject + ".csproj"),
                ProjectFile(
                    apiProject,
                    settings.Namespace,
                    package.ApiDescription,
                    package.TaggedWith("api;interfaces"),
                    referencedProjects: [contractsProject],
                    http: false,
                    package),
                true));
        }

        files.AddRange(new (string Path, string Text, bool EndsWithNewline)[]
        {
            (
                Path.Combine(sdkDirectory, sdkProject + ".csproj"),
                ProjectFile(
                    sdkProject,
                    settings.Namespace,
                    package.ClientDescription,
                    package.TaggedWith("rest;api;httpclient"),
                    apiProject is null ? [contractsProject] : [apiProject, contractsProject],
                    http: true,
                    package),
                true),
            (
                Path.Combine(sdkDirectory, settings.ClientClassName + ".cs"),
                Fill(Client, settings, sdkProject, contractsProject)
                    .Replace("{{baseUrl}}", Literal(ClientBaseUrl(baseUrl)), StringComparison.Ordinal),
                false),
            (
                Path.Combine(apiDirectory ?? sdkDirectory, "Transport", "ApiResponse.cs"),
                Fill(ApiResponse, settings, sdkProject, contractsProject),
                false),
            (
                Path.Combine(apiDirectory ?? sdkDirectory, "Transport", "ApiError.cs"),
                Fill(ApiError, settings, sdkProject, contractsProject),
                false),
            (
                Path.Combine(sdkDirectory, settings.ServiceName + "Json.cs"),
                Fill(JsonSettings, settings, sdkProject, contractsProject),
                false),
            (
                Path.Combine(sdkDirectory, settings.ServiceName + "DiscriminatorConverterFactory.cs"),
                Fill(DiscriminatorFactory, settings, sdkProject, contractsProject),
                false),
            (
                Path.Combine(sdkDirectory, settings.ServiceName + "ServiceCollectionExtensions.cs"),
                Fill(ServiceCollectionExtensions, settings, sdkProject, contractsProject),
                false),
        });

        if (consumerDirectory is not null)
        {
            // A consumer is a runnable app rather than a package, so it references the Sdk and carries
            // no package block of its own; the scaffold never overwrites one that exists.
            var consumerProject = Path.GetFileName(Path.TrimEndingDirectorySeparator(consumerDirectory));
            files.Add((
                Path.Combine(consumerDirectory, consumerProject + ".csproj"),
                ConsumerProjectFile(consumerProject, settings.Namespace, sdkProject),
                true));
            files.Add((
                Path.Combine(consumerDirectory, "Program.cs"),
                Fill(ConsumerProgram, settings, sdkProject, contractsProject)
                    .Replace("{{envPrefix}}", EnvPrefix(settings.ServiceName), StringComparison.Ordinal),
                false));
        }

        // The solution comes last so it lists project files this pass has already laid out.
        var solution = Solution(
            sdkDirectory, apiDirectory, contractsDirectory, consumerDirectory, solutionName);
        files.Add((solution.Path, solution.Text, true));

        foreach (var (path, text, endsWithNewline) in files)
        {
            try
            {
                var normalized = text
                    .Replace("\r\n", "\n", StringComparison.Ordinal)
                    .TrimEnd('\n');
                var content = (endsWithNewline ? normalized + "\n" : normalized)
                    .Replace("\n", "\r\n", StringComparison.Ordinal);
                var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content);

                produced.Add(path);
                if (File.Exists(path))
                {
                    kept.Add(path);

                    // A kept file holding exactly the bytes this run would have written is the
                    // generator's own, so the manifest may later delete it; an edited one is not.
                    if (File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                    {
                        owned.Add((path, OutputManifest.HashOf(bytes)));
                    }

                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
                written.Add(path);
                owned.Add((path, OutputManifest.HashOf(bytes)));
            }
            catch (Exception exception)
            {
                warnings.Add($"could not scaffold '{path}': {exception.Message}");
            }
        }

        return solution.Path;
    }

    /// <summary>
    /// The solution that opens the projects this pass wrote. The SDK project, or the split container
    /// that holds the projects instead, names it and gives it its folder; every project is listed
    /// relative to that folder with the forward slashes a solution file uses on every platform.
    /// <paramref name="solutionName"/> names it when the folder cannot: a split run with no container
    /// sits in the root, whose own name would name a tree rather than the projects.
    /// </summary>
    private static (string Path, string Text) Solution(
        string sdkDirectory,
        string? apiDirectory,
        string contractsDirectory,
        string? consumerDirectory,
        string? solutionName = null)
    {
        var sdk = Path.TrimEndingDirectorySeparator(sdkDirectory);
        var application = apiDirectory is null ? null : Path.TrimEndingDirectorySeparator(apiDirectory);

        // The split container names the solution and holds it; without one the SDK project is named
        // and the folder beside it holds the file.
        var directory = application is null
            ? Path.GetDirectoryName(sdk) ?? sdk
            : Path.GetDirectoryName(application) ?? sdk;
        var name = solutionName ??
            Path.GetFileName(application is null ? sdk : directory);

        // Contracts first, then the interfaces, the client and the consumer: each project only
        // references ones above it.
        var projects = new List<string> { contractsDirectory };
        if (apiDirectory is not null)
        {
            projects.Add(apiDirectory);
        }

        projects.Add(sdk);
        if (consumerDirectory is not null)
        {
            projects.Add(consumerDirectory);
        }

        var lines = new List<string> { "<Solution>" };
        foreach (var folder in projects.Select(Path.TrimEndingDirectorySeparator))
        {
            var leaf = Path.GetFileName(folder);
            var relative = Path
                .GetRelativePath(directory, Path.Combine(folder, leaf + ".csproj"))
                .Replace('\\', '/');
            lines.Add($"  <Project Path=\"{Xml(relative)}\" />");
        }

        lines.Add("</Solution>");

        return (
            Path.Combine(directory, name + ".slnx"),
            string.Join("\n", lines) + "\n");
    }

    /// <summary>Escapes a value for a C# string literal, since a server URL may carry quotes or slashes.</summary>
    private static string Literal(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    /// <summary>
    /// The API root the client names. A document may spell the default port out
    /// (<c>https://host:443/api/</c>); the URI form drops it, which is how the checked-in client reads.
    /// </summary>
    private static string ClientBaseUrl(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
        {
            return baseUrl;
        }

        var text = uri.AbsoluteUri;
        return text.EndsWith('/') ? text : text + "/";
    }

    /// <summary>Escapes a value for XML element text; a project name or tag may carry <c>&amp;</c>.</summary>
    private static string Xml(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);

    private static string Fill(string template, CodeGenSettings settings, string sdkProject, string contractsProject) =>
        template
            .Replace("{{sdkNamespace}}", settings.Namespace, StringComparison.Ordinal)
            .Replace("{{contractsNamespace}}", settings.ContractsNamespace, StringComparison.Ordinal)
            .Replace("{{client}}", settings.ClientClassName, StringComparison.Ordinal)
            .Replace("{{interface}}", settings.ApiInterfaceName, StringComparison.Ordinal)
            .Replace("{{attribute}}", settings.DiscriminatorAttributeName, StringComparison.Ordinal)
            .Replace("{{service}}", settings.ServiceName, StringComparison.Ordinal)
            .Replace("{{targetFramework}}", TargetFramework, StringComparison.Ordinal)
            .Replace("{{sdkProject}}", sdkProject, StringComparison.Ordinal)
            .Replace("{{contractsProject}}", contractsProject, StringComparison.Ordinal);

    /// <summary>
    /// The project file both scaffolded csproj files share: the build properties, the package block
    /// and, for the client, the contracts reference and the HTTP package. Every package property is
    /// written, with the author's value or a placeholder, never this repository's own.
    /// </summary>
    private static string ProjectFile(
        string projectName,
        string rootNamespace,
        string description,
        string tags,
        IReadOnlyList<string> referencedProjects,
        bool http,
        PackageBlock package)
    {
        var lines = new List<string>
        {
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            string.Empty,
            "  <PropertyGroup>",
            $"    <TargetFramework>{TargetFramework}</TargetFramework>",
            $"    <AssemblyName>{Xml(projectName)}</AssemblyName>",
            $"    <RootNamespace>{Xml(rootNamespace)}</RootNamespace>",
            "    <Nullable>enable</Nullable>",
            "    <ImplicitUsings>enable</ImplicitUsings>",
            "    <GenerateDocumentationFile>true</GenerateDocumentationFile>",
            "  </PropertyGroup>",
            string.Empty,
            "  <PropertyGroup>",
            $"    <PackageId>{Xml(projectName)}</PackageId>",
            $"    <Version>{Xml(package.Version)}</Version>",
            $"    <Authors>{Xml(package.Author)}</Authors>",
            $"    <Description>{Xml(description)}</Description>",
        };

        if (tags.Length > 0)
        {
            lines.Add($"    <PackageTags>{Xml(tags)}</PackageTags>");
        }

        if (package.License.Length > 0)
        {
            lines.Add($"    <PackageLicenseExpression>{Xml(package.License)}</PackageLicenseExpression>");
        }

        if (package.Readme.Length > 0)
        {
            lines.Add("    <PackageReadmeFile>README.md</PackageReadmeFile>");
        }

        if (package.Icon.Length > 0)
        {
            lines.Add("    <PackageIcon>icon-128.png</PackageIcon>");
        }

        if (package.Url.Length > 0)
        {
            lines.Add($"    <PackageProjectUrl>{Xml(package.Url)}</PackageProjectUrl>");
            lines.Add($"    <RepositoryUrl>{Xml(package.Url)}</RepositoryUrl>");
            lines.Add("    <RepositoryType>git</RepositoryType>");
        }

        lines.Add($"    <Copyright>{Xml(package.Copyright)}</Copyright>");
        lines.Add("  </PropertyGroup>");
        lines.Add(string.Empty);

        if (package.Readme.Length > 0 || package.Icon.Length > 0)
        {
            lines.Add("  <ItemGroup>");
            if (package.Readme.Length > 0)
            {
                lines.Add(
                    $"    <None Include=\"{Xml(package.Readme)}\" Pack=\"true\" PackagePath=\"README.md\" />");
            }

            if (package.Icon.Length > 0)
            {
                lines.Add(
                    $"    <None Include=\"{Xml(package.Icon)}\" Pack=\"true\" PackagePath=\"icon-128.png\" />");
            }

            lines.Add("  </ItemGroup>");
            lines.Add(string.Empty);
        }

        if (referencedProjects.Count > 0)
        {
            lines.Add("  <ItemGroup>");
            foreach (var referenced in referencedProjects)
            {
                lines.Add(
                    $"    <ProjectReference Include=\"..\\{Xml(referenced)}\\{Xml(referenced)}.csproj\" />");
            }

            lines.Add("  </ItemGroup>");
            lines.Add(string.Empty);

            if (http)
            {
                lines.Add("  <ItemGroup>");
                lines.Add("    <PackageReference Include=\"Microsoft.Extensions.Http\" Version=\"11.0.0\" />");
                lines.Add("  </ItemGroup>");
                lines.Add(string.Empty);
            }
        }

        lines.Add("</Project>");
        return string.Join("\n", lines) + "\n";
    }

    /// <summary>A console app that references the Sdk, so the tree opens with something runnable.</summary>
    private static string ConsumerProjectFile(string projectName, string rootNamespace, string sdkProject) => $"""
        <Project Sdk="Microsoft.NET.Sdk">

          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <TargetFramework>net10.0</TargetFramework>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
            <RootNamespace>{Xml(rootNamespace)}</RootNamespace>
          </PropertyGroup>

          <ItemGroup>
            <ProjectReference Include="..\{Xml(sdkProject)}\{Xml(sdkProject)}.csproj" />
          </ItemGroup>

        </Project>

        """;

    /// <summary>The installation and token come from the environment, never from the document.</summary>
    private static string EnvPrefix(string serviceName) =>
        new(serviceName
            .Select(letter => char.IsLetterOrDigit(letter) ? char.ToUpperInvariant(letter) : '_')
            .ToArray());

    /// <summary>The package values both csproj files declare, derived from the run and its project names.</summary>
    private sealed record PackageBlock(
        string Version,
        string Author,
        string Url,
        string Tags,
        string License,
        string Readme,
        string Icon,
        string Copyright,
        string ClientDescription,
        string ContractsDescription,
        string ApiDescription)
    {
        public static PackageBlock From(
            GenerationOptions options,
            string sdkProject,
            string? apiProject,
            string contractsProject)
        {
            var year = DateTime.UtcNow.Year.ToString(CultureInfo.InvariantCulture);

            return new PackageBlock(
                options.PackageVersion,
                options.PackageAuthor,
                options.PackageUrl,
                options.PackageTags.Trim(' ', ';'),
                options.PackageLicense.Trim(),
                options.PackageReadme,
                options.PackageIcon,
                $"Copyright (c) {year} {options.PackageCopyrightHolder}",
                options.PackageDescription ?? $"TODO: describe the {sdkProject} package.",
                options.PackageContractsDescription ?? $"TODO: describe the {contractsProject} package.",
                options.PackageApiDescription ??
                    $"TODO: describe the {apiProject ?? sdkProject} package.");
        }

        /// <summary>
        /// Joins the author's tags with ones only this kind of project carries; the placeholder is
        /// left alone rather than given a tail it would have to carry.
        /// </summary>
        public string TaggedWith(string tail) =>
            Tags.Length == 0 || Tags == GenerationOptions.DefaultPackageTags
                ? Tags
                : Tags + ";" + tail;
    }

    private const string Attribute = """
        namespace {{contractsNamespace}};

        /// <summary>
        /// Marks a model that {{service}} discriminates with a type property such as
        /// <c>$type</c>. Unlike <see cref="System.Text.Json.Serialization.JsonPolymorphicAttribute"/>,
        /// the converter does not require the discriminator to be the first JSON property and
        /// falls back to the declared type when it is missing.
        /// </summary>
        [AttributeUsage(AttributeTargets.Class, Inherited = false)]
        public sealed class {{attribute}}Attribute : Attribute
        {
            /// <summary>Creates the mapping from discriminator values to CLR types.</summary>
            /// <param name="propertyName">JSON property that carries the type name, usually <c>$type</c>.</param>
            /// <param name="entries">Alternating discriminator values and <see cref="Type"/> objects.</param>
            /// <remarks>
            /// A trailing value without a type, or a pair whose first element is not a string, is ignored.
            /// The map is ordinal and case-sensitive, matching the schema names {{service}} sends.
            /// </remarks>
            public {{attribute}}Attribute(string propertyName, params object[] entries)
            {
                PropertyName = propertyName;
                for (var index = 0; index + 1 < entries.Length; index += 2)
                {
                    if (entries[index] is string value && entries[index + 1] is Type type)
                    {
                        Types[value] = type;
                    }
                }
            }

            /// <summary>JSON property that carries the type name.</summary>
            public string PropertyName { get; }

            /// <summary>Discriminator value to CLR type map.</summary>
            public Dictionary<string, Type> Types { get; } = new(StringComparer.Ordinal);
        }
        """;

    private const string Client = """
        using System.Globalization;
        using System.Net;
        using System.Net.Http.Headers;
        using System.Text;
        using System.Text.Json;
        using System.Text.Json.Serialization;

        namespace {{sdkNamespace}};

        /// <summary>
        /// Hand-written HTTP plumbing for the generated {{service}} REST client. The typed
        /// operations live in the <c>Features</c> folder and extend this partial class.
        /// </summary>
        /// <remarks>
        /// An instance is safe for concurrent calls and keeps no per-request state. It owns an
        /// <see cref="HttpClient"/> only when it was constructed with a base URL and token; wrapping an
        /// existing client leaves ownership and the <c>Authorization</c> header to the caller.
        /// </remarks>
        public sealed partial class {{client}} : {{interface}}, IDisposable
        {
            /// <summary>The API root published by the OpenAPI document.</summary>
            /// <remarks>
            /// A placeholder from the spec, not a working installation. Pass the API root of your own
            /// server to the constructor.
            /// </remarks>
            public static readonly Uri DefaultBaseUrl = new("{{baseUrl}}");

            private static readonly JsonSerializerOptions SerializerOptions = {{service}}Json.Options;

            private readonly HttpClient _httpClient;
            private readonly bool _disposeHttpClient;
            private readonly Uri _baseUri;

            /// <summary>
            /// Wraps an existing <see cref="HttpClient"/>, using its base address when one
            /// is set and <see cref="DefaultBaseUrl"/> otherwise. The client is not disposed
            /// by this instance.
            /// </summary>
            /// <param name="httpClient">The client whose connection pool and handler chain are reused.</param>
            /// <exception cref="ArgumentNullException">
            /// <paramref name="httpClient"/> is <see langword="null"/>.
            /// </exception>
            /// <remarks>
            /// The <c>Authorization</c> header is not added or copied: configure it on
            /// <paramref name="httpClient"/> before calling this constructor. The base address is
            /// normalized to end with <c>/</c>; relative routes are resolved against it.
            /// </remarks>
            public {{client}}(HttpClient httpClient)
                : this(httpClient, disposeHttpClient: false)
            {
            }

            /// <summary>
            /// Creates a client for a {{service}} installation that authenticates every request
            /// with a permanent token.
            /// </summary>
            /// <param name="baseUrl">
            /// The API root, for example <c>https://host/api</c>. A trailing slash is optional.
            /// </param>
            /// <param name="permanentToken">A {{service}} permanent token, sent as a bearer token.</param>
            /// <exception cref="ArgumentNullException">
            /// <paramref name="baseUrl"/> or <paramref name="permanentToken"/> is <see langword="null"/>.
            /// </exception>
            /// <exception cref="ArgumentException">
            /// <paramref name="baseUrl"/> or <paramref name="permanentToken"/> is empty or whitespace.
            /// </exception>
            /// <exception cref="UriFormatException">
            /// <paramref name="baseUrl"/> is not a valid absolute URI.
            /// </exception>
            /// <remarks>
            /// This constructor creates and owns the <see cref="HttpClient"/>, so disposing the client also
            /// disposes the connection pool. The base URL must include the deployment path (<c>/api</c>);
            /// it is not appended for you.
            /// </remarks>
            public {{client}}(string baseUrl, string permanentToken)
                : this(new HttpClient(), disposeHttpClient: true)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
                ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

                _baseUri = NormalizeBaseUri(new Uri(baseUrl, UriKind.Absolute));
                _httpClient.BaseAddress = _baseUri;
                _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", permanentToken);
            }

            private {{client}}(HttpClient httpClient, bool disposeHttpClient)
            {
                ArgumentNullException.ThrowIfNull(httpClient);

                _httpClient = httpClient;
                _disposeHttpClient = disposeHttpClient;
                _baseUri = httpClient.BaseAddress is { } address ? NormalizeBaseUri(address) : DefaultBaseUrl;
            }

            private static Uri NormalizeBaseUri(Uri uri) =>
                uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");

            /// <summary>
            /// Builds a request URI whose query keeps the RFC 3986 reserved characters literal in
            /// the parameters a document declares with <c>allowReserved</c>.
            /// </summary>
            /// <param name="relativePath">The route with its path values already escaped.</param>
            /// <param name="query">The query pairs in the order they are sent.</param>
            /// <param name="allowReserved">
            /// The wire names of the pairs whose value is percent-encoded except for the reserved
            /// characters; every other pair is encoded in full.
            /// </param>
            private Uri BuildUriReserved(
                string relativePath,
                List<KeyValuePair<string, string?>> query,
                params string[] allowReserved) =>
                BuildUri(relativePath, query, null, allowReserved);

            private Uri BuildUri(
                string relativePath,
                List<KeyValuePair<string, string?>>? query = null,
                string? rawQuery = null,
                string[]? allowReserved = null)
            {
                var builder = new StringBuilder(relativePath);
                if (!string.IsNullOrEmpty(rawQuery))
                {
                    builder.Append('?').Append(rawQuery);
                }
                else if (query is { Count: > 0 })
                {
                    builder.Append('?');
                    for (var index = 0; index < query.Count; index++)
                    {
                        if (index > 0)
                        {
                            builder.Append('&');
                        }

                        builder.Append(Uri.EscapeDataString(query[index].Key));
                        builder.Append('=');
                        builder.Append(allowReserved is not null && Array.IndexOf(allowReserved, query[index].Key) >= 0
                            ? ReservedQueryValue(query[index].Value)
                            : Uri.EscapeDataString(query[index].Value ?? string.Empty));
                    }
                }

                return new Uri(_baseUri, builder.ToString());
            }

            /// <summary>
            /// Percent-encodes a query value the way <see cref="Uri.EscapeDataString(string)"/>
            /// does, except for the RFC 3986 reserved characters an <c>allowReserved</c> parameter
            /// keeps literal. The four that would end the pair or the query — <c>&amp;</c>,
            /// <c>=</c>, <c>+</c> and <c>#</c> — stay encoded, so a value cannot rewrite the
            /// query around it.
            /// </summary>
            private static string ReservedQueryValue(string? value)
            {
                var escaped = Uri.EscapeDataString(value ?? string.Empty);
                foreach (var (encoded, literal) in ReservedQueryLiterals)
                {
                    escaped = escaped.Replace(encoded, literal, StringComparison.Ordinal);
                }

                return escaped;
            }

            private static readonly (string Encoded, string Literal)[] ReservedQueryLiterals =
            [
                ("%21", "!"), ("%24", "$"), ("%27", "'"), ("%28", "("), ("%29", ")"),
                ("%2A", "*"), ("%2C", ","), ("%2F", "/"), ("%3A", ":"), ("%3B", ";"),
                ("%3F", "?"), ("%40", "@"), ("%5B", "["), ("%5D", "]"),
            ];

            /// <summary>
            /// Fills the <c>{name}</c> placeholders of an <see cref="ApiEndpoints"/> template with
            /// already-escaped path values, in the order the placeholders appear.
            /// </summary>
            private static string BuildPath(string template, params string[] values)
            {
                var builder = new StringBuilder(template.Length);
                var value = 0;

                for (var index = 0; index < template.Length; index++)
                {
                    if (template[index] != '{')
                    {
                        builder.Append(template[index]);
                        continue;
                    }

                    var end = template.IndexOf('}', index + 1);
                    if (end < 0 || value >= values.Length)
                    {
                        throw new FormatException($"Route template '{template}' has an unmatched or unbound placeholder.");
                    }

                    builder.Append(values[value++]);
                    index = end;
                }

                return builder.ToString();
            }

            private static HttpContent JsonBody<T>(T body, string contentType = "application/json") =>
                new StringContent(JsonSerializer.Serialize(body, SerializerOptions), Encoding.UTF8, contentType);

            private static HttpContent FormBody<T>(T body) =>
                new FormUrlEncodedContent(FormEntries(JsonSerializer.SerializeToElement(body, SerializerOptions)));

            private static IEnumerable<KeyValuePair<string, string>> FormEntries(JsonElement element)
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    yield break;
                }

                foreach (var property in element.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in property.Value.EnumerateArray())
                        {
                            yield return new KeyValuePair<string, string>(property.Name, FormValue(item));
                        }
                    }
                    else
                    {
                        yield return new KeyValuePair<string, string>(property.Name, FormValue(property.Value));
                    }
                }
            }

            private static string FormValue(JsonElement value) => value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? string.Empty,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                _ => value.GetRawText(),
            };

            /// <summary>Builds an <c>application/x-www-form-urlencoded</c> query string.</summary>
            private static string? FormQueryString(JsonElement? value) =>
                value is { } element && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
                    ? string.Join(
                        '&',
                        FormEntries(element).Select(entry =>
                            Uri.EscapeDataString(entry.Key) + "=" +
                            Uri.EscapeDataString(entry.Value).Replace("%20", "+", StringComparison.Ordinal)))
                    : null;

            /// <summary>Builds a query string from a JSON value.</summary>
            private static string? JsonQueryString(JsonElement? value) =>
                value is { } element && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
                    ? element.ValueKind == JsonValueKind.String
                        ? element.GetString()
                        : Uri.EscapeDataString(element.GetRawText())
                    : null;

            private async Task<ApiResponse> SendEnvelopeAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
                return new ApiResponse(envelope.StatusCode, envelope.Headers, envelope.Error);
            }

            private async Task<ApiResponse<T>> SendEnvelopeAsync<T>(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
                var data = envelope.Error is not null || string.IsNullOrWhiteSpace(envelope.Payload)
                    ? default!
                    : JsonSerializer.Deserialize<T>(envelope.Payload, SerializerOptions)!;
                return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers, envelope.Error);
            }

            /// <summary>
            /// Sends the request and reads a body the signature cannot make nullable. A failed
            /// response carries an error instead of this type, so the envelope keeps its data at the
            /// default; a success that carries no body, or one that deserializes to null, is a
            /// contract violation, so it throws rather than handing the caller an envelope whose data
            /// the return type denies.
            /// </summary>
            private async Task<ApiResponse<T>> SendRequiredEnvelopeAsync<T>(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
                if (envelope.Error is not null)
                {
                    return new ApiResponse<T>(default!, envelope.StatusCode, envelope.Headers, envelope.Error);
                }

                if (string.IsNullOrWhiteSpace(envelope.Payload))
                {
                    throw new InvalidOperationException(
                        $"The response to {request.Method} {request.RequestUri} carried no body.");
                }

                var data = JsonSerializer.Deserialize<T>(envelope.Payload, SerializerOptions)
                    ?? throw new InvalidOperationException(
                        $"The response to {request.Method} {request.RequestUri} deserialized to null.");
                return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers);
            }

            private async Task<ApiResponse<IReadOnlyList<T>>> SendArrayEnvelopeAsync<T>(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
                IReadOnlyList<T> items = Array.Empty<T>();
                if (envelope.Error is null && !string.IsNullOrWhiteSpace(envelope.Payload))
                {
                    items = JsonSerializer.Deserialize<List<T>>(envelope.Payload, SerializerOptions) ?? items;
                }

                return new ApiResponse<IReadOnlyList<T>>(items, envelope.StatusCode, envelope.Headers, envelope.Error);
            }

            private async Task<ApiResponse<string>> SendTextEnvelopeAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, cancellationToken).ConfigureAwait(false);
                return new ApiResponse<string>(envelope.Payload, envelope.StatusCode, envelope.Headers, envelope.Error);
            }

            private async Task<ApiResponse<byte[]>> SendBytesEnvelopeAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                using var response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    return new ApiResponse<byte[]>(
                        Array.Empty<byte>(),
                        response.StatusCode,
                        CollectHeaders(response),
                        ApiError.Read(response.StatusCode, request.RequestUri, body));
                }

                var payload = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                return new ApiResponse<byte[]>(payload, response.StatusCode, CollectHeaders(response));
            }

            private async Task<ResponseEnvelope> SendAndReadAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                using var response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var headers = CollectHeaders(response);
                return response.IsSuccessStatusCode
                    ? new ResponseEnvelope(payload, response.StatusCode, headers, Error: null)
                    : new ResponseEnvelope(
                        payload,
                        response.StatusCode,
                        headers,
                        ApiError.Read(response.StatusCode, request.RequestUri, payload));
            }

            /// <summary>
            /// Copies the response headers, content headers included, into one case-insensitive map. A
            /// header sent more than once is joined the way the specification combines its values.
            /// </summary>
            private static IReadOnlyDictionary<string, string> CollectHeaders(HttpResponseMessage response)
            {
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var header in response.Headers)
                {
                    headers[header.Key] = string.Join(", ", header.Value);
                }

                foreach (var header in response.Content.Headers)
                {
                    headers[header.Key] = string.Join(", ", header.Value);
                }

                return headers;
            }

            private readonly record struct ResponseEnvelope(
                string Payload,
                HttpStatusCode StatusCode,
                IReadOnlyDictionary<string, string> Headers,
                ApiError? Error);

            /// <summary>
            /// Disposes the underlying <see cref="HttpClient"/> when this instance created it. A wrapped
            /// client is left open for its owner.
            /// </summary>
            public void Dispose()
            {
                if (_disposeHttpClient)
                {
                    _httpClient.Dispose();
                }
            }
        }
        """;

    private const string ConsumerProgram = """
        using {{sdkNamespace}};

        // The installation and its token come from the environment: the document's own base URL is a
        // placeholder, so nothing here points at a real server by accident.
        var address = Environment.GetEnvironmentVariable("{{envPrefix}}_URL");
        var token = Environment.GetEnvironmentVariable("{{envPrefix}}_TOKEN");
        if (string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(token))
        {
            Console.Error.WriteLine("set {{envPrefix}}_URL and {{envPrefix}}_TOKEN to run the consumer.");
            return 1;
        }

        using var client = new {{client}}(address, token);
        Console.WriteLine($"client:   {client.GetType().Name}");
        Console.WriteLine($"base url: {address}");
        Console.WriteLine("The typed operations live on the client; add the calls this consumer needs.");
        return 0;
        """;

    private const string ApiResponse = """
        using System.Net;

        namespace {{sdkNamespace}};

        /// <summary>
        /// The status code, headers and failure of a response, for a method whose response carries no
        /// body.
        /// </summary>
        /// <remarks>
        /// Every generated method answers an envelope, so the status code is always available and a
        /// response header has somewhere to go even when the document declares none. A non-success
        /// status does not throw: it fills <see cref="Error"/> instead.
        /// </remarks>
        public class ApiResponse
        {
            /// <summary>Creates the envelope of a response that carries no body.</summary>
            /// <param name="statusCode">The HTTP status code the server answered with.</param>
            /// <param name="headers">The response headers, keyed case-insensitively.</param>
            /// <param name="error">The failure, when the status code is not a 2xx success.</param>
            public ApiResponse(
                HttpStatusCode statusCode,
                IReadOnlyDictionary<string, string> headers,
                ApiError? error = null)
            {
                StatusCode = statusCode;
                Headers = headers;
                Error = error;
            }

            /// <summary>The HTTP status code the server answered with.</summary>
            public HttpStatusCode StatusCode { get; }

            /// <summary>
            /// The response headers, keyed case-insensitively, with the content headers among them. A
            /// header the server sent more than once is joined with <c>", "</c>, the form the
            /// specification gives a repeated header value.
            /// </summary>
            public IReadOnlyDictionary<string, string> Headers { get; }

            /// <summary>True when <see cref="StatusCode"/> is a 2xx success.</summary>
            public bool IsSuccess => (int)StatusCode is >= 200 and < 300;

            /// <summary>
            /// The failure a non-2xx status produces: the status code, the request URI, the raw body
            /// and that body parsed as JSON. It is null for a successful response, and a failed method
            /// returns its envelope rather than throwing.
            /// </summary>
            public ApiError? Error { get; }
        }

        /// <summary>
        /// A generated method's response: the deserialized body together with its status code and
        /// headers.
        /// </summary>
        /// <typeparam name="T">The type the response body is deserialized as.</typeparam>
        public sealed class ApiResponse<T> : ApiResponse
        {
            private readonly T _data;

            /// <summary>Creates the envelope of a response that carries a body.</summary>
            /// <param name="data">The deserialized response body.</param>
            /// <param name="statusCode">The HTTP status code the server answered with.</param>
            /// <param name="headers">The response headers, keyed case-insensitively.</param>
            /// <param name="error">The failure, when the status code is not a 2xx success.</param>
            public ApiResponse(
                T data,
                HttpStatusCode statusCode,
                IReadOnlyDictionary<string, string> headers,
                ApiError? error = null)
                : base(statusCode, headers, error)
            {
                _data = data;
            }

            /// <summary>
            /// The deserialized response body. A failed response carries no body of this type, so
            /// reading this throws: check <see cref="ApiResponse.IsSuccess"/>, or read
            /// <see cref="ApiResponse.Error"/>, when the status may be a failure.
            /// </summary>
            /// <exception cref="InvalidOperationException">
            /// <see cref="ApiResponse.Error"/> is not null, so the response carries no body of this type.
            /// </exception>
            public T Data => Error is null
                ? _data
                : throw new InvalidOperationException(Error.Message);
        }
        """;

    private const string ApiError = """
        using System.Net;
        using System.Text.Json;

        namespace {{sdkNamespace}};

        /// <summary>
        /// The failure a generated method returns for a non-success status: the status code, the
        /// request URI and the raw body, with the body parsed when it is JSON.
        /// </summary>
        /// <param name="StatusCode">The HTTP status code the server answered with.</param>
        /// <param name="RequestUri">The full request URI, when known.</param>
        /// <param name="Body">The raw response body, which usually carries the error message.</param>
        public sealed record ApiError(HttpStatusCode StatusCode, Uri? RequestUri, string Body)
        {
            /// <summary>
            /// The body parsed as a JSON value, or null when it is empty or not JSON. {{service}}
            /// usually answers with <c>{"error":"...","error_description":"..."}</c>, so the text is
            /// read from the payload rather than guessed at here.
            /// </summary>
            public JsonElement? Content { get; init; }

            /// <summary>A one-line summary of the failure.</summary>
            public string Message => $"{{service}} returned {(int)StatusCode} ({StatusCode}) for {RequestUri}.";

            /// <summary>Reads a failure, parsing its body when the body is JSON.</summary>
            /// <param name="statusCode">The HTTP status code the server answered with.</param>
            /// <param name="requestUri">The full request URI, when known.</param>
            /// <param name="body">The raw response body.</param>
            public static ApiError Read(HttpStatusCode statusCode, Uri? requestUri, string body) =>
                new(statusCode, requestUri, body) { Content = Parse(body) };

            private static JsonElement? Parse(string body)
            {
                if (string.IsNullOrWhiteSpace(body))
                {
                    return null;
                }

                try
                {
                    using var document = JsonDocument.Parse(body);
                    return document.RootElement.Clone();
                }
                catch (JsonException)
                {
                    return null;
                }
            }
        }
        """;

    private const string JsonSettings = """
        using System.Text.Json;
        using System.Text.Json.Serialization;

        namespace {{sdkNamespace}};

        /// <summary>Serializer settings shared by the generated client.</summary>
        internal static class {{service}}Json
        {
            internal static readonly JsonSerializerOptions Options = Create(discriminating: true);

            /// <summary>Same settings without the discriminating converter, used to avoid recursion.</summary>
            internal static readonly JsonSerializerOptions Fallback = Create(discriminating: false);

            private static JsonSerializerOptions Create(bool discriminating)
            {
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                };

                if (discriminating)
                {
                    options.Converters.Add(new {{service}}DiscriminatorConverterFactory());
                }

                return options;
            }
        }
        """;

    private const string DiscriminatorFactory = """
        using System.Reflection;
        using System.Text.Json;
        using System.Text.Json.Serialization;
        using {{contractsNamespace}};

        namespace {{sdkNamespace}};

        internal sealed class {{service}}DiscriminatorConverterFactory : JsonConverterFactory
        {
            public override bool CanConvert(Type typeToConvert) =>
                typeToConvert.GetCustomAttribute<{{attribute}}Attribute>(inherit: false) is not null;

            public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
                (JsonConverter)Activator.CreateInstance(
                    typeof(Converter<>).MakeGenericType(typeToConvert),
                    typeToConvert.GetCustomAttribute<{{attribute}}Attribute>(inherit: false))!;

            private sealed class Converter<T> : JsonConverter<T>
                where T : class
            {
                private readonly string _propertyName;
                private readonly Dictionary<string, Type> _types;
                private readonly Dictionary<Type, string> _values;

                public Converter({{attribute}}Attribute attribute)
                {
                    _propertyName = attribute.PropertyName;
                    _types = attribute.Types;
                    _values = attribute.Types
                        .GroupBy(static pair => pair.Value)
                        .ToDictionary(static group => group.Key, static group => group.First().Key);
                }

                public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
                {
                    using var document = JsonDocument.ParseValue(ref reader);
                    var element = document.RootElement;
                    var target = typeof(T);

                    if (element.ValueKind == JsonValueKind.Object &&
                        element.TryGetProperty(_propertyName, out var discriminator) &&
                        discriminator.ValueKind == JsonValueKind.String &&
                        discriminator.GetString() is { } value &&
                        _types.TryGetValue(value, out var mapped))
                    {
                        target = mapped;
                    }

                    var settings = target == typeof(T) ? {{service}}Json.Fallback : options;
                    return (T?)element.Deserialize(target, settings);
                }

                public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
                {
                    var actual = value.GetType();
                    var settings = actual == typeof(T) ? {{service}}Json.Fallback : options;
                    var element = JsonSerializer.SerializeToElement(value, actual, settings);

                    writer.WriteStartObject();
                    writer.WriteString(_propertyName, _values.TryGetValue(actual, out var discriminant) ? discriminant : actual.Name);
                    foreach (var property in element.EnumerateObject())
                    {
                        if (!property.NameEquals(_propertyName))
                        {
                            property.WriteTo(writer);
                        }
                    }

                    writer.WriteEndObject();
                }
            }
        }
        """;

    private const string ServiceCollectionExtensions = """
        using System.Net.Http.Headers;
        using Microsoft.Extensions.DependencyInjection;

        namespace {{sdkNamespace}};

        /// <summary>Registers the {{service}} client with dependency injection.</summary>
        public static class {{service}}ServiceCollectionExtensions
        {
            /// <summary>
            /// Registers <see cref="{{interface}}"/> as a typed <see cref="HttpClient"/> that targets
            /// <paramref name="baseAddress"/> and sends <paramref name="permanentToken"/> as a bearer token.
            /// </summary>
            /// <param name="services">The service collection to add the client to.</param>
            /// <param name="baseAddress">The API root, for example <c>https://host/api</c>.</param>
            /// <param name="permanentToken">A {{service}} permanent token.</param>
            /// <returns>The builder, so the primary handler of the client can be configured further.</returns>
            /// <exception cref="ArgumentNullException">
            /// <paramref name="services"/>, <paramref name="baseAddress"/> or
            /// <paramref name="permanentToken"/> is <see langword="null"/>.
            /// </exception>
            /// <exception cref="ArgumentException">
            /// <paramref name="permanentToken"/> is empty or whitespace.
            /// </exception>
            /// <remarks>
            /// Registers <see cref="{{interface}}"/> with a typed <see cref="HttpClient"/> whose base address
            /// is set verbatim; the client normalizes it later and does not append <c>/api</c>. The client
            /// resolves to a transient, so do not capture it in a singleton.
            /// </remarks>
            public static IHttpClientBuilder Add{{service}}Api(
                this IServiceCollection services,
                Uri baseAddress,
                string permanentToken)
            {
                ArgumentNullException.ThrowIfNull(services);
                ArgumentNullException.ThrowIfNull(baseAddress);
                ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

                return services.AddHttpClient<{{interface}}, {{client}}>(client =>
                {
                    client.BaseAddress = baseAddress;
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", permanentToken);
                });
            }
        }
        """;
}