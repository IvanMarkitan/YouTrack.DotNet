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
    /// Answers the hand-written runtime a generated tree needs as data and writes nothing: the client
    /// transport, the response and error wrappers and the serializer options. A project file, a
    /// solution, the DI extensions and the webhook hosting files are left out — a caller that places
    /// sources into a compilation has no project to describe, and a DI extension needs a package such
    /// a caller cannot add — so the rest compiles against the base framework alone. The consumer
    /// folder is ignored: a consumer is a runnable app, and nothing is written here for it to be
    /// placed in.
    /// </summary>
    public static IReadOnlyList<GeneratedSource> RenderRuntime(ScaffoldRequest request)
    {
        var rendered = new List<GeneratedSource>();
        Write(
            request with { ConsumerDirectory = null, RenderOnly = true },
            new ScaffoldJournal(rendered, [], [], [], []));

        var extension = request.Settings.ServiceName + "ServiceCollectionExtensions.cs";
        var receivers = request.Settings.ServiceName + "ReceiverRegistrations.cs";
        var dispatcher = request.Settings.ServiceName + "ReceiverDispatcher.cs";
        return rendered
            .Where(file => file.Path.EndsWith(".cs", StringComparison.Ordinal))
            .Where(file => !file.Path.EndsWith(extension, StringComparison.Ordinal))
            .Where(file => !file.Path.EndsWith(receivers, StringComparison.Ordinal))
            .Where(file => !file.Path.EndsWith(dispatcher, StringComparison.Ordinal))
            .Where(file => !file.Path.EndsWith(ReceiverResultFileName, StringComparison.Ordinal))
            .ToList();
    }

    /// <summary>
    /// Adds the missing scaffold files under the request's folder pair; reports what it kept, writes
    /// the files still missing through <see cref="GeneratedFileWriter"/> and answers them as data too,
    /// and returns the path of the solution that lists them. The journal collects every path the pass
    /// targets and the hash of each file it writes or finds already holding exactly those bytes, so a
    /// later run can tell its own output from the author's edits.
    /// </summary>
    public static string Write(ScaffoldRequest request, ScaffoldJournal journal)
    {
        var (
            settings,
            options,
            sdkDirectory,
            apiDirectory,
            contractsDirectory,
            consumerDirectory,
            baseUrl,
            license,
            contact,
            externalDocs,
            solutionName,
            renderOnly,
            security,
            receivers) = request;
        var (outgoing, kept, produced, owned, warnings) = journal;
        var clientCertificate = security?.RequiresClientCertificate == true;
        var sdkProject = Path.GetFileName(Framework.TrimEndingDirectorySeparator(sdkDirectory));
        var contractsProject = Path.GetFileName(Framework.TrimEndingDirectorySeparator(contractsDirectory));
        var apiProject = apiDirectory is null
            ? null
            : Path.GetFileName(Framework.TrimEndingDirectorySeparator(apiDirectory));
        var package = PackageBlock.From(options, sdkProject, apiProject, contractsProject, license, contact);
        var securityFile = SecuritySchemesFile(settings, security);

        // The checked-in runtime files carry no trailing newline while the csproj files do, so the
        // scaffolded copies match them byte for byte and a regeneration leaves no git diff. Project
        // files indent by two spaces and every file ends its lines with CRLF, the conventions
        // .editorconfig sets for csproj, slnx and C#; a repository that declares others reformats
        // what the scaffold lays down rather than the other way round.
        //
        // Every project file names a readme, so the default name gets the file the scaffold writes;
        // a path the author chose names their own file, which stays theirs to supply.
        (string Path, string Text, bool EndsWithNewline)? PackageReadme(
            string directory,
            string projectName,
            string description) =>
            package.Readme == GenerationOptions.DefaultPackageReadme
                ? (Path.Combine(directory, package.Readme),
                    Readme(projectName, description, externalDocs),
                    true)
                : null;
        var files = new List<(string Path, string Text, bool EndsWithNewline)>
        {
            (
                Path.Combine(contractsDirectory, contractsProject + ".csproj"),
                ProjectFile(
                    new(
                        contractsProject,
                        settings.ContractsNamespace,
                        package.ContractsDescription,
                        package.TaggedWith("contracts;models"),
                        ReferencedProjects: [],
                        package)),
                true),
        };

        if (PackageReadme(contractsDirectory, contractsProject, package.ContractsDescription) is { } contractsReadme)
        {
            files.Add(contractsReadme);
        }

        if (apiProject is not null)
        {
            // The interfaces and endpoint constants name the models, so Api references Contracts and
            // the client project references both.
            files.Add((
                Path.Combine(apiDirectory!, apiProject + ".csproj"),
                ProjectFile(
                    new(
                        apiProject,
                        settings.Namespace,
                        package.ApiDescription,
                        package.TaggedWith("api;interfaces"),
                        ReferencedProjects: [contractsProject],
                        package)),
                true));

            if (PackageReadme(apiDirectory!, apiProject, package.ApiDescription) is { } apiReadme)
            {
                files.Add(apiReadme);
            }
        }

        if (PackageReadme(sdkDirectory, sdkProject, package.ClientDescription) is { } sdkReadme)
        {
            files.Add(sdkReadme);
        }

        files.AddRange(new (string Path, string Text, bool EndsWithNewline)[]
        {
            (
                Path.Combine(sdkDirectory, sdkProject + ".csproj"),
                ProjectFile(
                    new(
                        sdkProject,
                        settings.Namespace,
                        package.ClientDescription,
                        package.TaggedWith("rest;api;httpclient"),
                        ReferencedProjects: apiProject is null ? [contractsProject] : [apiProject, contractsProject],
                        package,
                        Http: true,
                        Resilience: options.Resilience)),
                true),
            (
                Path.Combine(sdkDirectory, settings.ClientClassName + ".cs"),
                Fill(Client, settings, sdkProject, contractsProject)
                    .Replace("{{baseUrl}}", Literal(ClientBaseUrl(baseUrl)), StringComparison.Ordinal)
                    .Replace(
                        "{{binarySend}}",
                        options.BufferBinaryResponses ? BytesBinarySend : StreamBinarySend,
                        StringComparison.Ordinal),
                false),
            (
                Path.Combine(apiDirectory ?? sdkDirectory, TreeFolders.Transport, "ApiResponse.cs"),
                Fill(ApiResponse, settings, sdkProject, contractsProject),
                false),
            (
                Path.Combine(apiDirectory ?? sdkDirectory, TreeFolders.Transport, "ApiError.cs"),
                Fill(ApiError, settings, sdkProject, contractsProject)
                    .Replace(
                        "{{problemUsing}}",
                        settings.ProblemType is null ? string.Empty : settings.ContractsImport,
                        StringComparison.Ordinal)
                    .Replace("{{problemMember}}", ProblemMember(settings), StringComparison.Ordinal),
                false),
            (
                Path.Combine(
                    apiDirectory ?? sdkDirectory,
                    TreeFolders.Transport,
                    settings.ServiceName + "BearerTokenHandler.cs"),
                Fill(BearerTokenHandler, settings, sdkProject, contractsProject),
                false),
            (
                Path.Combine(sdkDirectory, settings.ServiceName + "Json.cs"),
                Fill(JsonSettings, settings, sdkProject, contractsProject)
                    .Replace(
                        "{{typeInfoResolver}}",
                        renderOnly ? string.Empty : GeneratedResolver(settings),
                        StringComparison.Ordinal)
                    .Replace(
                        "{{typeInfo}}",
                        renderOnly ? ReflectedTypeInfo : GeneratedTypeInfo(settings),
                        StringComparison.Ordinal),
                false),
            (
                Path.Combine(sdkDirectory, settings.ServiceName + "ServiceCollectionExtensions.cs"),
                Fill(ServiceCollectionExtensions, settings, sdkProject, contractsProject)
                    .Replace(
                        "{{builder}}",
                        clientCertificate || options.Resilience ? BuilderDeclaration : ReturnStatement,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{certificateUsing}}",
                        clientCertificate ? CertificateUsing : string.Empty,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{certificateParameter}}",
                        clientCertificate ? CertificateParameter : string.Empty,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{certificateParamDoc}}",
                        clientCertificate ? CertificateParamDoc : string.Empty,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{certificateDoc}}",
                        clientCertificate ? CertificateDoc : string.Empty,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{certificateBlock}}",
                        clientCertificate ? CertificateBlock : string.Empty,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{resilienceTail}}",
                        options.Resilience ? ResilienceTail : clientCertificate ? CertificateReturn : string.Empty,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{resilienceDoc}}",
                        options.Resilience ? ResilienceDoc : string.Empty,
                        StringComparison.Ordinal)
                    .Replace(
                        "{{securityDoc}}",
                        securityFile is null ? string.Empty : SecurityDoc(settings.ServiceName),
                        StringComparison.Ordinal),
                false),
        });

        if (securityFile is not null)
        {
            files.Add((
                Path.Combine(sdkDirectory, settings.ServiceName + "SecuritySchemes.cs"),
                securityFile,
                false));
        }

        var receiverFile = ReceiverRegistrationsFile(settings, receivers);
        if (receiverFile is not null)
        {
            files.Add((
                Path.Combine(sdkDirectory, settings.ServiceName + "ReceiverRegistrations.cs"),
                receiverFile,
                false));
        }

        var dispatcherFile = ReceiverDispatcherFile(settings, receivers);
        if (dispatcherFile is not null)
        {
            files.Add((
                Path.Combine(sdkDirectory, settings.ServiceName + "ReceiverDispatcher.cs"),
                dispatcherFile,
                false));
            files.Add((
                Path.Combine(sdkDirectory, TreeFolders.Transport, ReceiverResultFileName),
                ReceiverResultFile(settings),
                false));
        }

        if (consumerDirectory is not null)
        {
            // A consumer is a runnable app rather than a package, so it references the Sdk and carries
            // no package block of its own; the scaffold never overwrites one that exists.
            var consumerProject = Path.GetFileName(Framework.TrimEndingDirectorySeparator(consumerDirectory));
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

                // A render-only pass answers every file whether or not one already sits there, so a
                // caller reading the set gets the whole runtime rather than what a tree was missing.
                if (renderOnly)
                {
                    outgoing.Add(new GeneratedSource(path, content));
                    owned.Add((path, OutputManifest.HashOf(bytes)));
                    continue;
                }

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

                // A file still to be laid down is written through the same adapter every other file
                // goes through, and answered as well so the run can hand the whole set back.
                var file = new GeneratedSource(path, content);
                GeneratedFileWriter.Write(file);
                outgoing.Add(file);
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
        var sdk = Framework.TrimEndingDirectorySeparator(sdkDirectory);
        var application = apiDirectory is null ? null : Framework.TrimEndingDirectorySeparator(apiDirectory);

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
        foreach (var folder in projects.Select(Framework.TrimEndingDirectorySeparator))
        {
            var leaf = Path.GetFileName(folder);
            var relative = Framework
                .RelativePath(directory, Path.Combine(folder, leaf + ".csproj"))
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

    /// <summary>The media types a delivery declares, as the array literal one dispatch case compares to.</summary>
    private static string MediaTypeLiteral(Delivery delivery) =>
        "[" + string.Join(", ", delivery.ContentTypes.Select(static type => "\"" + Literal(type) + "\"")) + "]";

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

    /// <summary>
    /// The resolver a written runtime names, pointing at the context the same run emits. A render-only
    /// pass leaves it out: a Roslyn generator cannot complete a context another generator declares, so
    /// the text such a caller compiles resolves metadata by reflection instead.
    /// </summary>
    private static string GeneratedResolver(CodeGenSettings settings) =>
        string.Join(
            "\n",
            "        // The metadata comes from the generated context, so a trimmed or AOT-published",
            "        // build still reads and writes the models; a type the context does not list",
            "        // throws rather than being resolved by reflection at run time.",
            "        TypeInfoResolver = " + settings.ServiceName + "JsonContext.Default,");

    /// <summary>
    /// The metadata lookup a written runtime uses: the generated context answers it for the options
    /// the client configures, and a type the context does not list fails here rather than at the
    /// serializer, which would otherwise resolve it by reflection and break a trimmed build.
    /// </summary>
    private static string GeneratedTypeInfo(CodeGenSettings settings) => $$"""
        (JsonTypeInfo<T>)(((IJsonTypeInfoResolver){{settings.ServiceName}}JsonContext.Default)
                    .GetTypeInfo(typeof(T), Options)
                    ?? throw new NotSupportedException(
                        $"The generated context lists no metadata for {typeof(T)}."));
        """;

    /// <summary>
    /// The lookup a render-only runtime uses: no context is emitted beside it, because a Roslyn
    /// generator cannot see another generator's output, so the options resolve metadata themselves.
    /// </summary>
    private const string ReflectedTypeInfo = "(JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));";

    /// <summary>
    /// The member the failure record carries when the document describes its
    /// <c>application/problem+json</c> body: a property read through the serializer settings the
    /// client already uses, so the failure's own members are typed rather than left as raw JSON. The
    /// empty string when the document describes no single failure shape, which leaves the raw
    /// <c>Content</c> as the only way to read a failed body.
    /// </summary>
    private static string ProblemMember(CodeGenSettings settings)
    {
        if (settings.ProblemType is not { } type)
        {
            return string.Empty;
        }

        var contract = settings.Contract(type);
        var json = settings.ServiceName + "Json";
        return "\n" + string.Join(
            "\n",
            "            /// <summary>",
            "            /// The body read as the <c>application/problem+json</c> document the API",
            "            /// declares, or null when the body is not JSON or does not fit that shape.",
            "            /// <see cref=\"Content\"/> keeps the body either way, so a failure shape the",
            "            /// document does not describe is still readable.",
            "            /// </summary>",
            $"            public {contract}? Problem =>",
            "                Content is { } content ? ProblemOf(content) : null;",
            "",
            $"            private static {contract}? ProblemOf(JsonElement content)",
            "            {",
            "                try",
            "                {",
            $"                    return JsonSerializer.Deserialize<{contract}>(",
            "                        content,",
            $"                        {json}.TypeInfo<{contract}>());",
            "                }",
            "                catch (JsonException)",
            "                {",
            "                    return null;",
            "                }",
            "            }") + "\n";
    }

    private static string Fill(string template, CodeGenSettings settings, string sdkProject, string contractsProject) =>
        template
            .Replace("{{sdkNamespace}}", settings.Namespace, StringComparison.Ordinal)
            .Replace("{{contractsNamespace}}", settings.ContractsNamespace, StringComparison.Ordinal)
            .Replace("{{client}}", settings.ClientClassName, StringComparison.Ordinal)
            .Replace("{{interface}}", settings.ApiInterfaceName, StringComparison.Ordinal)
            .Replace("{{service}}", settings.ServiceName, StringComparison.Ordinal)
            .Replace("{{targetFramework}}", TargetFramework, StringComparison.Ordinal)
            .Replace("{{sdkProject}}", sdkProject, StringComparison.Ordinal)
            .Replace("{{contractsProject}}", contractsProject, StringComparison.Ordinal);

    /// <summary>
    /// The values one project file is written from: the project's name and root namespace, the
    /// package block it carries, the projects it references and the two switches the client project
    /// alone turns on.
    /// </summary>
    private sealed record ProjectFileRequest(
        string ProjectName,
        string RootNamespace,
        string Description,
        Option<string> Tags,
        IReadOnlyList<string> ReferencedProjects,
        PackageBlock Package,
        bool Http = false,
        bool Resilience = false);

    /// <summary>
    /// The project file both scaffolded csproj files share: the build properties, the package block
    /// and, for the client, the contracts reference and the HTTP package. Every package property is
    /// written, with the author's value or a placeholder, never this repository's own.
    /// </summary>
    private static string ProjectFile(ProjectFileRequest request)
    {
        var (projectName, rootNamespace, description, tags, referencedProjects, package, http, resilience) =
            request;
        var tagText = tags.OrElse(GenerationOptions.DefaultPackageTags);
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
            "    <EnableNETAnalyzers>true</EnableNETAnalyzers>",
            "    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>",
            "    <IsTrimmable>true</IsTrimmable>",
            "    <IsAotCompatible>true</IsAotCompatible>",
            "  </PropertyGroup>",
            string.Empty,
            "  <PropertyGroup>",
            $"    <PackageId>{Xml(projectName)}</PackageId>",
            $"    <Version>{Xml(package.Version)}</Version>",
            $"    <Authors>{Xml(package.Author)}</Authors>",
            $"    <Description>{Xml(description)}</Description>",
        };

        if (tagText.Length > 0)
        {
            lines.Add($"    <PackageTags>{Xml(tagText)}</PackageTags>");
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
                if (resilience)
                {
                    lines.Add(
                        "    <PackageReference Include=\"Microsoft.Extensions.Http.Resilience\" Version=\"11.0.0\" />");
                }

                lines.Add("  </ItemGroup>");
                lines.Add(string.Empty);
            }
        }

        lines.Add("</Project>");
        return string.Join("\n", lines) + "\n";
    }

    /// <summary>
    /// The readme a package project ships: the package's name, the description the project file
    /// already carries, and, when the document points at prose with <c>externalDocs</c>, the link a
    /// reader follows. Plain markdown, so the package renders it as written.
    /// </summary>
    private static string Readme(string projectName, string description, string? externalDocs)
    {
        var lines = new List<string>
        {
            $"# {projectName}",
            string.Empty,
            description,
        };

        if (externalDocs is not null)
        {
            lines.Add(string.Empty);
            lines.Add($"See [the API documentation]({externalDocs}).");
        }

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

    /// <summary>
    /// The package values both csproj files declare, derived from the run and its project names. A
    /// value the author did not give is resolved to its documented default here, so the placeholder
    /// is never what the options hold.
    /// </summary>
    private sealed record PackageBlock(
        string Version,
        string Author,
        string Url,
        Option<string> Tags,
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
            string contractsProject,
            string? documentLicense,
            SpecContact? contact)
        {
            return new PackageBlock(
                options.PackageVersion,
                ResolvedAuthor(options.PackageAuthor, contact),
                ResolvedUrl(options.PackageUrl, contact),
                options.PackageTags.Map(static tags => tags.Trim(' ', ';')),
                options.PackageLicense
                    .OrElse(documentLicense ?? GenerationOptions.DefaultPackageLicense)
                    .Trim(),
                options.PackageReadme.OrElse(GenerationOptions.DefaultPackageReadme),
                options.PackageIcon.OrElse(GenerationOptions.DefaultPackageIcon),
                $"Copyright (c) {options.PackageCopyrightYear} {options.PackageCopyrightHolder}",
                options.PackageDescription ?? $"TODO: describe the {sdkProject} package.",
                options.PackageContractsDescription ?? $"TODO: describe the {contractsProject} package.",
                options.PackageApiDescription ??
                    $"TODO: describe the {apiProject ?? sdkProject} package.");
        }

        /// <summary>
        /// The author both projects declare: the flag when it names one, the document's contact name
        /// when it does not, and the placeholder when neither does. The placeholder is how "not
        /// given" reaches the options, since the author has no absent value of its own.
        /// </summary>
        private static string ResolvedAuthor(string given, SpecContact? contact) =>
            given == GenerationOptions.DefaultPackageAuthor && contact?.Name is { } name ? name : given;

        /// <summary>
        /// The project URL both projects declare: the flag when given — an empty one still leaves the
        /// property out — the document's contact URL when it names one, and the placeholder otherwise.
        /// </summary>
        private static string ResolvedUrl(Option<string> given, SpecContact? contact) =>
            given.OrElse(contact?.Url ?? GenerationOptions.DefaultPackageUrl);

        /// <summary>
        /// Joins the author's tags with ones only this kind of project carries. Nothing given stays
        /// nothing, and a value the author gave stays as it is, so a scaffold writes the placeholder
        /// exactly rather than a placeholder with a tail. A tag the author already listed is not
        /// repeated, so naming one of the project's own tags in the answers changes nothing.
        /// </summary>
        public Option<string> TaggedWith(string tail) => Tags.Map(
            tags => tags.Length == 0 || tags == GenerationOptions.DefaultPackageTags
                ? tags
                : MissingTags(tags, tail) is { Length: > 0 } missing
                    ? tags + ";" + missing
                    : tags);

        /// <summary>The tail's own tags the author's list does not already carry, joined in order.</summary>
        private static string MissingTags(string tags, string tail) =>
            string.Join(
                ";",
                tail.Split(';').Where(candidate =>
                    candidate.Length > 0 &&
                    !tags.Split(';').Any(
                        given => string.Equals(given, candidate, StringComparison.OrdinalIgnoreCase))));
    }

    private const string Client = """
        using System.Globalization;
        using System.Net;
        using System.Text;
        using System.Text.Json;
        using System.Text.Json.Serialization;

        namespace {{sdkNamespace}};

        /// <summary>
        /// Hand-written HTTP plumbing for the generated {{service}} REST client. The typed
        /// operations live in the <c>Features</c> folder and extend this partial class.
        /// </summary>
        /// <remarks>
        /// An instance is safe for concurrent calls and keeps no per-request state. It wraps a
        /// caller-owned <see cref="HttpClient"/>: ownership and the <c>Authorization</c> header stay
        /// with the caller, and this type never disposes the client.
        /// </remarks>
        public sealed partial class {{client}} : {{interface}}
        {
            /// <summary>The API root published by the OpenAPI document.</summary>
            /// <remarks>
            /// A placeholder from the spec, not a working installation. A wrapped client with no base
            /// address resolves its routes against this one, so set the address of your own server
            /// before wrapping it.
            /// </remarks>
            public static readonly Uri DefaultBaseUrl = new("{{baseUrl}}");

            private readonly HttpClient _httpClient;
            private readonly Uri _baseUri;

            /// <summary>
            /// Wraps a caller-owned <see cref="HttpClient"/>, using its base address when one
            /// is set and <see cref="DefaultBaseUrl"/> otherwise.
            /// </summary>
            /// <param name="httpClient">The client whose connection pool and handler chain are reused.</param>
            /// <exception cref="ArgumentNullException">
            /// <paramref name="httpClient"/> is <see langword="null"/>.
            /// </exception>
            /// <remarks>
            /// The <c>Authorization</c> header is not added or copied: configure it on
            /// <paramref name="httpClient"/> before calling this constructor, or register the client
            /// through <c>Add{{service}}Api</c>, which takes the token instead. The base address is
            /// normalized to end with <c>/</c>; relative routes are resolved against it. This instance
            /// never disposes <paramref name="httpClient"/>.
            /// </remarks>
            public {{client}}(HttpClient httpClient)
            {
                ArgumentNullException.ThrowIfNull(httpClient);

                _httpClient = httpClient;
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
            /// or form field keeps literal. The four that would end the pair or the query —
            /// <c>&amp;</c>, <c>=</c>, <c>+</c> and <c>#</c> — stay encoded, so a value cannot
            /// rewrite the query or the form around it.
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
                new StringContent(
                    JsonSerializer.Serialize(body, {{service}}Json.TypeInfo<T>()),
                    Encoding.UTF8,
                    contentType);

            /// <summary>
            /// Wraps a body that carries bytes so the caller's progress sees them as the transport
            /// copies them, or answers the body unchanged when the caller asked for no reports.
            /// </summary>
            private static HttpContent Progress(HttpContent content, IProgress<long>? progress) =>
                progress is null ? content : new ProgressContent(content, progress);

            /// <summary>
            /// How one field of an <c>application/x-www-form-urlencoded</c> body is written: the
            /// <c>style</c> the document names, its <c>explode</c> when it names one, and whether
            /// the value keeps the reserved characters literal.
            /// </summary>
            private readonly record struct FormField(string Name, string Style = "form", bool? Explode = null, bool AllowReserved = false);

            /// <summary>
            /// Serializes a value as an <c>application/x-www-form-urlencoded</c> body, writing each
            /// field the way its <see cref="FormField"/> says and every other one the way the form
            /// serialization writes it.
            /// </summary>
            private static HttpContent FormBody<T>(T body, params FormField[] fields) =>
                FormContent(FormEntries(JsonSerializer.SerializeToElement(body, {{service}}Json.TypeInfo<T>()), fields));

            /// <summary>
            /// Joins the pairs into an <c>application/x-www-form-urlencoded</c> body, keeping a
            /// value's reserved characters literal when its field declares <c>allowReserved</c>.
            /// </summary>
            private static HttpContent FormContent(IEnumerable<(string Name, string Value, bool AllowReserved)> entries)
            {
                var text = string.Join(
                    '&',
                    entries.Select(entry =>
                        Uri.EscapeDataString(entry.Name) + "=" +
                        (entry.AllowReserved
                            ? ReservedQueryValue(entry.Value)
                            : Uri.EscapeDataString(entry.Value).Replace("%20", "+", StringComparison.Ordinal))));
                // Written by hand rather than through FormUrlEncodedContent, which encodes every
                // value in full: the content type is the one that class writes, so only a value
                // whose field keeps its reserved characters travels differently.
                var content = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
                content.Headers.TryAddWithoutValidation("Content-Type", "application/x-www-form-urlencoded");
                return content;
            }

            private static IEnumerable<(string Name, string Value, bool AllowReserved)> FormEntries(
                JsonElement element,
                FormField[]? fields = null)
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    yield break;
                }

                foreach (var property in element.EnumerateObject())
                {
                    if (FieldNamed(fields, property.Name) is { } field)
                    {
                        foreach (var (name, value) in FieldEntries(field, property.Value))
                        {
                            yield return (name, value, field.AllowReserved);
                        }

                        continue;
                    }

                    foreach (var entry in DefaultEntries(property.Name, property.Value))
                    {
                        yield return (entry.Name, entry.Value, false);
                    }
                }
            }

            /// <summary>The descriptor a field's wire name declares, or <see langword="null"/> when it declares none.</summary>
            private static FormField? FieldNamed(FormField[]? fields, string name)
            {
                if (fields is null)
                {
                    return null;
                }

                foreach (var field in fields)
                {
                    if (field.Name == name)
                    {
                        return field;
                    }
                }

                return null;
            }

            /// <summary>The pairs a field declared by the document is sent as, under its style and explode.</summary>
            private static IEnumerable<(string Name, string Value)> FieldEntries(FormField field, JsonElement value)
            {
                var explode = field.Explode ?? field.Style == "form";
                switch (field.Style)
                {
                    case "deepObject":
                        if (value.ValueKind != JsonValueKind.Object)
                        {
                            yield return (field.Name, FormValue(value));
                            yield break;
                        }

                        foreach (var property in value.EnumerateObject())
                        {
                            yield return (field.Name + "[" + property.Name + "]", FormValue(property.Value));
                        }

                        yield break;
                    case "spaceDelimited":
                    case "pipeDelimited":
                        if (value.ValueKind != JsonValueKind.Array)
                        {
                            yield return (field.Name, FormValue(value));
                            yield break;
                        }

                        var separator = field.Style == "spaceDelimited" ? " " : "|";
                        yield return (field.Name, string.Join(separator, value.EnumerateArray().Select(FormValue)));
                        yield break;
                    default:
                        if (value.ValueKind == JsonValueKind.Array)
                        {
                            if (explode)
                            {
                                foreach (var item in value.EnumerateArray())
                                {
                                    yield return (field.Name, FormValue(item));
                                }
                            }
                            else
                            {
                                yield return (field.Name, string.Join(",", value.EnumerateArray().Select(FormValue)));
                            }

                            yield break;
                        }

                        if (value.ValueKind == JsonValueKind.Object)
                        {
                            if (explode)
                            {
                                foreach (var property in value.EnumerateObject())
                                {
                                    yield return (property.Name, FormValue(property.Value));
                                }
                            }
                            else
                            {
                                yield return (field.Name, string.Join(",", value.EnumerateObject().Select(property => FormValue(property.Value))));
                            }

                            yield break;
                        }

                        yield return (field.Name, FormValue(value));
                        yield break;
                }
            }

            /// <summary>The pairs a field without an encoding entry is sent as: one per entry, or one for its value.</summary>
            private static IEnumerable<(string Name, string Value)> DefaultEntries(string name, JsonElement value)
            {
                if (value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in value.EnumerateArray())
                    {
                        yield return (name, FormValue(item));
                    }

                    yield break;
                }

                yield return (name, FormValue(value));
            }

            private static string FormValue(JsonElement value) => value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? string.Empty,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                _ => value.GetRawText(),
            };

            /// <summary>Adds the headers a part's encoding declares to the content carrying it.</summary>
            private static HttpContent WithHeaders(HttpContent content, params (string Name, string Value)[] headers)
            {
                foreach (var (name, value) in headers)
                {
                    content.Headers.TryAddWithoutValidation(name, value);
                }

                return content;
            }

            /// <summary>Builds an <c>application/x-www-form-urlencoded</c> query string.</summary>
            private static string? FormQueryString(JsonElement? value) =>
                value is { } element && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
                    ? string.Join(
                        '&',
                        FormEntries(element).Select(entry =>
                            Uri.EscapeDataString(entry.Name) + "=" +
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
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
                return new ApiResponse(envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
            }

            private async Task<ApiResponse<T>> SendEnvelopeAsync<T>(
                HttpRequestMessage request,
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
                var data = envelope.Error is not null || string.IsNullOrWhiteSpace(envelope.Payload)
                    ? default!
                    : JsonSerializer.Deserialize<T>(envelope.Payload, {{service}}Json.TypeInfo<T>())!;
                return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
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
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
                if (envelope.Error is not null)
                {
                    return new ApiResponse<T>(default!, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
                }

                if (string.IsNullOrWhiteSpace(envelope.Payload))
                {
                    throw new InvalidOperationException(
                        $"The response to {request.Method} {request.RequestUri} carried no body.");
                }

                var data = JsonSerializer.Deserialize<T>(envelope.Payload, {{service}}Json.TypeInfo<T>())
                    ?? throw new InvalidOperationException(
                        $"The response to {request.Method} {request.RequestUri} deserialized to null.");
                return new ApiResponse<T>(data, envelope.StatusCode, envelope.Headers, requestUri: envelope.RequestUri);
            }

            private async Task<ApiResponse<IReadOnlyList<T>>> SendArrayEnvelopeAsync<T>(
                HttpRequestMessage request,
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
                IReadOnlyList<T> items = [];
                if (envelope.Error is null && !string.IsNullOrWhiteSpace(envelope.Payload))
                {
                    items = JsonSerializer.Deserialize<List<T>>(envelope.Payload, {{service}}Json.TypeInfo<List<T>>()) ?? items;
                }

                return new ApiResponse<IReadOnlyList<T>>(items, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
            }

            private async Task<ApiResponse<string>> SendTextEnvelopeAsync(
                HttpRequestMessage request,
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                var envelope = await SendAndReadAsync(request, completion, cancellationToken).ConfigureAwait(false);
                return new ApiResponse<string>(envelope.Payload, envelope.StatusCode, envelope.Headers, envelope.Error, envelope.RequestUri);
            }

        {{binarySend}}

            /// <summary>
            /// Sends the request with the completion option the plan recorded and reads the body as a
            /// string: the whole body is needed either way, so a buffered answer is read once here.
            /// </summary>
            private async Task<ResponseEnvelope> SendAndReadAsync(
                HttpRequestMessage request,
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                using var response = await _httpClient
                    .SendAsync(request, completion, cancellationToken)
                    .ConfigureAwait(false);
                var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var headers = CollectHeaders(response);
                return response.IsSuccessStatusCode
                    ? new ResponseEnvelope(payload, response.StatusCode, headers, Error: null, request.RequestUri)
                    : new ResponseEnvelope(
                        payload,
                        response.StatusCode,
                        headers,
                        ApiError.Read(response.StatusCode, request.RequestUri, payload),
                        request.RequestUri);
            }

            /// <summary>
            /// Copies the response headers, content headers included, into one case-insensitive map. A
            /// header sent more than once is joined the way the specification combines its values.
            /// </summary>
            private static IReadOnlyDictionary<string, string> CollectHeaders(HttpResponseMessage response)
            {
                Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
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

            /// <summary>
            /// A request body that reports the bytes copied out of it: the wrapped content is written
            /// through a stream that counts what it takes, so the last report is the body's length
            /// whether the body is one buffer or a file read in chunks. The first report is zero, so a
            /// caller drawing a bar has a start and an end to place it between.
            /// </summary>
            private sealed class ProgressContent : HttpContent
            {
                private readonly HttpContent _inner;
                private readonly IProgress<long> _progress;

                public ProgressContent(HttpContent inner, IProgress<long> progress)
                {
                    _inner = inner;
                    _progress = progress;
                    foreach (var header in inner.Headers)
                    {
                        Headers.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }

                protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
                    SerializeToStreamAsync(stream, context, CancellationToken.None);

                protected override async Task SerializeToStreamAsync(
                    Stream stream,
                    TransportContext? context,
                    CancellationToken cancellationToken)
                {
                    _progress.Report(0);
                    await _inner
                        .CopyToAsync(new CountingStream(stream, _progress), cancellationToken)
                        .ConfigureAwait(false);
                }

                protected override bool TryComputeLength(out long length)
                {
                    length = _inner.Headers.ContentLength ?? 0;
                    return _inner.Headers.ContentLength is not null;
                }
            }

            /// <summary>
            /// A write-only stream that adds every write to a running total and reports it, so a
            /// caller sees the bytes the transport took rather than the bytes the body holds. It
            /// never disposes the stream it writes to, which the transport owns.
            /// </summary>
            private sealed class CountingStream : Stream
            {
                private readonly Stream _inner;
                private readonly IProgress<long> _progress;
                private long _written;

                public CountingStream(Stream inner, IProgress<long> progress)
                {
                    _inner = inner;
                    _progress = progress;
                }

                public override bool CanRead => false;

                public override bool CanSeek => false;

                public override bool CanWrite => true;

                public override long Length => throw new NotSupportedException();

                public override long Position
                {
                    get => throw new NotSupportedException();
                    set => throw new NotSupportedException();
                }

                public override void Flush() => _inner.Flush();

                public override Task FlushAsync(CancellationToken cancellationToken) =>
                    _inner.FlushAsync(cancellationToken);

                public override int Read(byte[] buffer, int offset, int count) =>
                    throw new NotSupportedException();

                public override long Seek(long offset, SeekOrigin origin) =>
                    throw new NotSupportedException();

                public override void SetLength(long value) => throw new NotSupportedException();

                public override void Write(byte[] buffer, int offset, int count)
                {
                    _inner.Write(buffer, offset, count);
                    _progress.Report(_written += count);
                }

                public override void Write(ReadOnlySpan<byte> buffer)
                {
                    _inner.Write(buffer);
                    _progress.Report(_written += buffer.Length);
                }

                public override async Task WriteAsync(
                    byte[] buffer,
                    int offset,
                    int count,
                    CancellationToken cancellationToken)
                {
                    await _inner
                        .WriteAsync(buffer.AsMemory(offset, count), cancellationToken)
                        .ConfigureAwait(false);
                    _progress.Report(_written += count);
                }

                public override async ValueTask WriteAsync(
                    ReadOnlyMemory<byte> buffer,
                    CancellationToken cancellationToken = default)
                {
                    await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
                    _progress.Report(_written += buffer.Length);
                }
            }

            private readonly record struct ResponseEnvelope(
                string Payload,
                HttpStatusCode StatusCode,
                IReadOnlyDictionary<string, string> Headers,
                ApiError? Error,
                Uri? RequestUri);
        }
        """;

    private const string ConsumerProgram = """
        using System.Net.Http.Headers;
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

        // The client wraps a caller-owned HttpClient and never disposes it, and the header stays with
        // the caller too, so both are set here before the client is built.
        using var http = new HttpClient { BaseAddress = new Uri(address) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var client = new {{client}}(http);
        Console.WriteLine($"client:   {client.GetType().Name}");
        Console.WriteLine($"base url: {address}");
        Console.WriteLine("The typed operations live on the client; add the calls this consumer needs.");
        return 0;
        """;

    private const string ApiResponse = """
        using System.Net;
        using System.Net.Http.Headers;
        using System.Runtime.CompilerServices;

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
            /// <param name="requestUri">The URI the request was sent to, which a relative link resolves against.</param>
            public ApiResponse(
                HttpStatusCode statusCode,
                IReadOnlyDictionary<string, string> headers,
                ApiError? error = null,
                Uri? requestUri = null)
            {
                StatusCode = statusCode;
                Headers = headers;
                Error = error;
                RequestUri = requestUri;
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
            /// The URI the request was sent to, which a relative <c>Link</c> target resolves
            /// against. Null when the envelope was built without one.
            /// </summary>
            public Uri? RequestUri { get; }

            /// <summary>
            /// What the server asked the caller to wait for before retrying, read from the
            /// <c>Retry-After</c> header: <see cref="RetryConditionHeaderValue.Delta"/> when the
            /// header carries a delay in seconds, <see cref="RetryConditionHeaderValue.Date"/> when
            /// it carries an HTTP-date. Null when the header is absent or is neither form, which
            /// includes a server that repeated it, since one value is what the header means.
            /// </summary>
            public RetryConditionHeaderValue? RetryAfter =>
                Headers.TryGetValue("Retry-After", out var value) &&
                RetryConditionHeaderValue.TryParse(value, out var retryAfter)
                    ? retryAfter
                    : null;

            /// <summary>
            /// The target of the <c>rel="next"</c> link in the <c>Link</c> header — RFC 8288 — as a
            /// <see cref="Uri"/>: an absolute target as the server wrote it, a relative one resolved
            /// against <see cref="RequestUri"/>. Null when the response carries no such relation, when
            /// it carries one whose target is not a URI, or when a relative target has no request URI
            /// to resolve against.
            /// </summary>
            public Uri? Next => LinkTarget("next");

            /// <summary>
            /// The failure a non-2xx status produces: the status code, the request URI, the raw body
            /// and that body parsed as JSON. It is null for a successful response, and a failed method
            /// returns its envelope rather than throwing.
            /// </summary>
            public ApiError? Error { get; }

            /// <summary>
            /// The target a <c>Link</c> header names for one relation, resolved the way
            /// <see cref="Next"/> resolves it. A repeated header has already been joined into one
            /// value, so every link-value the response carries is read here.
            /// </summary>
            private Uri? LinkTarget(string relation)
            {
                if (!Headers.TryGetValue("Link", out var header) || string.IsNullOrWhiteSpace(header))
                {
                    return null;
                }

                foreach (var value in LinkValues(header))
                {
                    if (LinkOf(value) is not { } link || !link.Relations.Contains(relation, StringComparer.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (Uri.TryCreate(link.Target, UriKind.Absolute, out var absolute))
                    {
                        return absolute;
                    }

                    return RequestUri is not null && Uri.TryCreate(RequestUri, link.Target, out var resolved)
                        ? resolved
                        : null;
                }

                return null;
            }

            /// <summary>
            /// The link-values of a <c>Link</c> header, split on the commas between them: a comma
            /// inside a target's angle brackets, or inside a quoted parameter, does not end the value.
            /// </summary>
            private static IEnumerable<string> LinkValues(string header)
            {
                var start = 0;
                var inTarget = false;
                var inQuotes = false;
                for (var index = 0; index < header.Length; index++)
                {
                    switch (header[index])
                    {
                        case '<' when !inQuotes:
                            inTarget = true;
                            break;
                        case '>' when !inQuotes:
                            inTarget = false;
                            break;
                        case '"' when !inTarget:
                            inQuotes = !inQuotes;
                            break;
                        case ',' when !inTarget && !inQuotes:
                            yield return header[start..index];
                            start = index + 1;
                            break;
                    }
                }

                yield return header[start..];
            }

            /// <summary>
            /// One link-value: the target its angle brackets hold and the relation types its
            /// <c>rel</c> parameter names, a space-separated list quoted as one value. Null when the
            /// value has no bracketed target, which is not a link at all.
            /// </summary>
            private static Link? LinkOf(string value)
            {
                var open = value.IndexOf('<');
                var close = open < 0 ? -1 : value.IndexOf('>', open + 1);
                if (open < 0 || close < 0)
                {
                    return null;
                }

                var target = value[(open + 1)..close].Trim();
                if (target.Length == 0)
                {
                    return null;
                }

                var relations = new List<string>();
                foreach (var parameter in value[(close + 1)..].Split(';'))
                {
                    var separator = parameter.IndexOf('=');
                    if (separator < 0 ||
                        !parameter[..separator].Trim().Equals("rel", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    relations.AddRange(
                        parameter[(separator + 1)..]
                            .Trim()
                            .Trim('"')
                            .Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
                }

                return new Link(target, relations);
            }

            /// <summary>One parsed link-value: its target and the relation types it names.</summary>
            private readonly record struct Link(string Target, IReadOnlyList<string> Relations);
        }

        /// <summary>
        /// A generated method's response: the deserialized body together with its status code and
        /// headers.
        /// </summary>
        /// <remarks>
        /// The envelope owns the body when the body is a <see cref="Stream"/>: that stream reads the
        /// live connection, so disposing the envelope closes the response and returns the connection
        /// instead of leaving one open behind a body nobody still holds. A deserialized model, a
        /// string or an array of bytes belongs to the caller, so the envelope leaves it alone.
        /// </remarks>
        /// <typeparam name="T">The type the response body is deserialized as.</typeparam>
        public sealed class ApiResponse<T> : ApiResponse, IDisposable
        {
            private readonly T _data;

            /// <summary>Creates the envelope of a response that carries a body.</summary>
            /// <param name="data">The deserialized response body.</param>
            /// <param name="statusCode">The HTTP status code the server answered with.</param>
            /// <param name="headers">The response headers, keyed case-insensitively.</param>
            /// <param name="error">The failure, when the status code is not a 2xx success.</param>
            /// <param name="requestUri">The URI the request was sent to, which a relative link resolves against.</param>
            public ApiResponse(
                T data,
                HttpStatusCode statusCode,
                IReadOnlyDictionary<string, string> headers,
                ApiError? error = null,
                Uri? requestUri = null)
                : base(statusCode, headers, error, requestUri)
            {
                _data = data;
            }

            /// <summary>
            /// The deserialized response body. A failed response carries no body of this type, so
            /// reading this throws: check <see cref="ApiResponse.IsSuccess"/>, or read
            /// <see cref="ApiResponse.Error"/>, when the status may be a failure.
            /// </summary>
            /// <remarks>
            /// A <see cref="Stream"/> body stays readable until the envelope is disposed; any other
            /// body stays readable after that too.
            /// </remarks>
            /// <exception cref="InvalidOperationException">
            /// <see cref="ApiResponse.Error"/> is not null, so the response carries no body of this type.
            /// </exception>
            public T Data => Error is null
                ? _data
                : throw new InvalidOperationException(Error.Message);

            /// <summary>
            /// Releases the connection a <see cref="Stream"/> body reads from, by disposing that
            /// stream. A body of any other type belongs to the caller and is left as it is.
            /// </summary>
            public void Dispose()
            {
                if (_data is Stream stream)
                {
                    stream.Dispose();
                }
            }

            /// <summary>
            /// Answers this page and then every page the <c>rel="next"</c> link reaches, asking
            /// <paramref name="fetch"/> for each one the previous page named.
            /// </summary>
            /// <remarks>
            /// The walk stops when a page names no next link, so a document that ends takes one
            /// request per page, and when a page names a URI the walk has already visited, so a
            /// server whose second page points back at its first ends the sequence instead of
            /// looping. A page is answered before its link is followed: the page a fetch returns is
            /// the one the next link is read from.
            /// </remarks>
            /// <param name="fetch">
            /// Asks for the page at a URI, with the caller's cancellation token, and answers its
            /// envelope. A page it answers that is not a success usually names no next link, which
            /// ends the walk.
            /// </param>
            /// <param name="cancellationToken">Stops the walk between one page and the next.</param>
            /// <returns>This page, then each page the next link reaches, in order.</returns>
            public async IAsyncEnumerable<ApiResponse<T>> FollowAsync(
                Func<Uri, CancellationToken, Task<ApiResponse<T>>> fetch,
                [EnumeratorCancellation] CancellationToken cancellationToken = default)
            {
                ArgumentNullException.ThrowIfNull(fetch);

                var visited = new HashSet<string>(StringComparer.Ordinal);
                var page = this;
                while (true)
                {
                    if (page.RequestUri is { } requestUri)
                    {
                        visited.Add(requestUri.AbsoluteUri);
                    }

                    yield return page;

                    if (page.Next is not { } next || !visited.Add(next.AbsoluteUri))
                    {
                        yield break;
                    }

                    page = await fetch(next, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        """;

    private const string ApiError = """
        using System.Net;
        using System.Text.Json;
        {{problemUsing}}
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
        {{problemMember}}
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
        using System.Text.Json.Serialization.Metadata;

        namespace {{sdkNamespace}};

        /// <summary>Serializer settings shared by the generated client.</summary>
        internal static class {{service}}Json
        {
            internal static readonly JsonSerializerOptions Options = new()
            {
        {{typeInfoResolver}}
                PropertyNameCaseInsensitive = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,

                // A union declares its types with [JsonPolymorphic] and [JsonDerivedType], and
                // System.Text.Json otherwise insists the discriminator be the first property;
                // {{service}} may write it anywhere in the object.
                AllowOutOfOrderMetadataProperties = true,
            };

            /// <summary>
            /// The metadata for <typeparamref name="T"/> as <see cref="Options"/> configures it, which
            /// the client passes to the serializer in place of the options object: the reflection
            /// overloads cannot be analyzed by a trimmed or AOT-published build.
            /// </summary>
            internal static JsonTypeInfo<T> TypeInfo<T>() =>
                {{typeInfo}}
        }
        """;

    private const string ServiceCollectionExtensions = """
        using Microsoft.Extensions.DependencyInjection;{{certificateUsing}}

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
            /// <param name="permanentToken">A {{service}} permanent token.</param>{{certificateParamDoc}}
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
            /// is set verbatim; the client normalizes it later and does not append <c>/api</c>. The token
            /// rides a <see cref="{{service}}BearerTokenHandler"/> attached to that client's pipeline
            /// rather than the client's default headers, and the handler is built for this registration
            /// alone instead of being put in the container, so no other registration can replace the
            /// credential this one was given.{{certificateDoc}}{{securityDoc}}
            /// The client resolves to a transient, so do not capture it in a singleton.{{resilienceDoc}}
            /// </remarks>
            public static IHttpClientBuilder Add{{service}}Api(
                this IServiceCollection services,
                Uri baseAddress,
                string permanentToken{{certificateParameter}})
            {
                ArgumentNullException.ThrowIfNull(services);
                ArgumentNullException.ThrowIfNull(baseAddress);
                ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

                {{builder}} services
                    .AddHttpClient<{{interface}}, {{client}}>(client => client.BaseAddress = baseAddress)
                    .AddHttpMessageHandler(() => new {{service}}BearerTokenHandler(permanentToken));{{certificateBlock}}{{resilienceTail}}
            }
        }
        """;

    private const string BearerTokenHandler = """
        using System.Net.Http.Headers;

        namespace {{sdkNamespace}};

        /// <summary>
        /// Sends {{service}}'s permanent token as a bearer token on every request of the client it is
        /// attached to.
        /// </summary>
        /// <remarks>
        /// The token is held by the handler instead of being written into the client's default headers,
        /// and the registration that attaches the handler builds it, so one container can register the
        /// client twice — another server, a rotated token — without one registration's credential
        /// reaching the other's pipeline. A handler is built per pipeline, never reused.
        /// </remarks>
        public sealed class {{service}}BearerTokenHandler : DelegatingHandler
        {
            private readonly string _permanentToken;

            /// <summary>Creates the handler that sends <paramref name="permanentToken"/>.</summary>
            /// <param name="permanentToken">A {{service}} permanent token.</param>
            /// <exception cref="ArgumentException">
            /// <paramref name="permanentToken"/> is empty or whitespace.
            /// </exception>
            public {{service}}BearerTokenHandler(string permanentToken)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(permanentToken);

                _permanentToken = permanentToken;
            }

            /// <summary>Adds the bearer token to the request and hands it to the inner handler.</summary>
            /// <param name="request">The request to send.</param>
            /// <param name="cancellationToken">Cancels the send.</param>
            /// <returns>The response the rest of the pipeline produced.</returns>
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _permanentToken);

                return base.SendAsync(request, cancellationToken);
            }
        }
        """;

    /// <summary>
    /// The statement the registration starts with: a direct <c>return</c>, or a declared builder the
    /// standard resilience pipeline is chained onto before it is returned. The tail adds that chain,
    /// and the remark explains it; both are empty when the run asks for neither.
    /// </summary>
    private const string ReturnStatement = "return";

    private const string BuilderDeclaration = "IHttpClientBuilder builder =";

    private const string ResilienceTail =
        "\n\n        builder.AddStandardResilienceHandler();\n        return builder;";

    private const string ResilienceDoc =
        "\n    /// The pipeline retries a transient failure, times it out and trips a circuit breaker,\n" +
        "    /// the standard resilience handler's defaults.";

    /// <summary>The using a registration that takes a certificate needs, and the none it takes otherwise.</summary>
    private const string CertificateUsing = "\nusing System.Security.Cryptography.X509Certificates;";

    private const string CertificateParameter = ",\n        X509Certificate2? clientCertificate = null";

    private const string CertificateParamDoc =
        "\n    /// <param name=\"clientCertificate\">" +
        "The client certificate the primary handler presents, or <see langword=\"null\"/> for none.</param>";

    private const string CertificateDoc =
        "\n    /// The document names a <c>mutualTLS</c> security scheme, whose credential is a client\n" +
        "    /// certificate rather than a value a request carries: <paramref name=\"clientCertificate\"/>\n" +
        "    /// becomes the primary handler's certificate, in the slot the transport presents it from.";

    /// <summary>
    /// The primary handler's certificate slot, written after the pipeline and before the resilience
    /// handler so a retry still rides the same connection. A registration without a certificate
    /// leaves it out, so its text is the one a document with no <c>mutualTLS</c> scheme always had.
    /// </summary>
    private const string CertificateBlock =
        "\n\n        if (clientCertificate is not null)\n" +
        "        {\n" +
        "            builder.ConfigurePrimaryHttpMessageHandler(\n" +
        "                () => new HttpClientHandler { ClientCertificates = { clientCertificate } });\n" +
        "        }";

    private const string CertificateReturn = "\n\n        return builder;";

    /// <summary>
    /// The remark that points a registration at the file stating the schemes' own details. A
    /// document whose named schemes state no such detail writes no file and adds no remark.
    /// </summary>
    private static string SecurityDoc(string service) =>
        "\n    /// The schemes' own details — an OAuth 2.0 flow's endpoints and scopes, an OpenID\n" +
        $"    /// Connect discovery document, a bearer format — are in <see cref=\"{service}SecuritySchemes\"/>.";

    /// <summary>
    /// The security-schemes file a run writes, or <c>null</c> when no named scheme states a detail
    /// the client does not already expose. The file is one static class per scheme whose members are
    /// the literals a caller needs: an OAuth flow's authorization, token and refresh URLs with the
    /// scopes it grants, an OpenID Connect discovery document, a bearer format, and 3.2's
    /// <c>deprecated</c>. A scheme whose only detail is the kind and the header or query name the
    /// client already carries contributes nothing.
    /// </summary>
    private static string? SecuritySchemesFile(CodeGenSettings settings, SecurityPlan? security)
    {
        var schemes = (security?.Named ?? [])
            .Where(static scheme => scheme.Flows.Count > 0 ||
                scheme.BearerFormat is { Length: > 0 } ||
                scheme.OpenIdConnectUrl is { Length: > 0 } ||
                scheme.Deprecated)
            .ToList();
        if (schemes.Count == 0)
        {
            return null;
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        return CodeWriter.Empty
            .WithLine($"namespace {settings.Namespace};")
            .WithLine()
            .WithLine("/// <summary>")
            .WithLine("/// The details the document states about each security scheme its operations name, so a")
            .WithLine("/// caller can read how a credential is obtained instead of treating every scheme as a")
            .WithLine("/// bearer token.")
            .WithLine("/// </summary>")
            .WithBlock(
                $"public static class {settings.ServiceName}SecuritySchemes",
                body => schemes.Aggregate(
                    body,
                    (writer, scheme) => SchemeClass(
                        writer,
                        Unique(Naming.Pascal(scheme.Name), used),
                        scheme)))
            .Text;
    }

    /// <summary>
    /// The registration through which a host supplies the receivers its document declares, or
    /// <c>null</c> when the document declares no delivery. Each receiver becomes one type parameter,
    /// so the host names the class it wrote for that delivery and the container builds it with its
    /// own dependencies; a webhook or callback added to the document then breaks that call until the
    /// host covers it, rather than failing at the first delivery.
    /// </summary>
    private static string? ReceiverRegistrationsFile(
        CodeGenSettings settings,
        IReadOnlyList<Delivery>? receivers)
    {
        if (receivers is not { Count: > 0 })
        {
            return null;
        }

        var text = new StringBuilder();
        text.Append("using System.Diagnostics.CodeAnalysis;\n");

        // A split run keeps the interfaces in the contracts project under a namespace of its own, so
        // the client project names it once here rather than on every line below.
        if (!string.Equals(settings.Namespace, settings.ContractsNamespace, StringComparison.Ordinal))
        {
            text.Append($"using {settings.ContractsNamespace};\n");
        }

        text.Append("using Microsoft.Extensions.DependencyInjection;\n\n");
        text.Append($"namespace {settings.Namespace};\n\n");
        text.Append("/// <summary>\n");
        text.Append("/// Registers the receiver a host implements for each delivery the document declares, so one\n");
        text.Append("/// container supplies every webhook the provider sends and every callback it makes.\n");
        text.Append("/// </summary>\n");
        text.Append($"public static class {settings.ServiceName}ReceiverRegistrations\n");
        text.Append("{\n");
        text.Append("    /// <summary>Registers one receiver per delivery the document declares.</summary>\n");

        foreach (var receiver in receivers)
        {
            text.Append($"    /// <typeparam name=\"{receiver.Parameter}\">The receiver of {receiver.Description}.</typeparam>\n");
        }

        text.Append("    /// <param name=\"services\">The service collection to add the receivers to.</param>\n");
        text.Append("    /// <returns>The same collection, so a caller can chain another registration.</returns>\n");
        text.Append(
            "    /// <exception cref=\"ArgumentNullException\"><paramref name=\"services\"/> is " +
            "<see langword=\"null\"/>.</exception>\n");
        text.Append($"    public static IServiceCollection Add{settings.ServiceName}Receivers<\n");
        for (var index = 0; index < receivers.Count; index++)
        {
            var receiver = receivers[index];

            // The container builds the implementation the host names, so the type parameter carries
            // the same constructors requirement the registration the analyzer checks declares.
            text.Append(
                $"        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] " +
                $"{receiver.Parameter}{(index == receivers.Count - 1 ? ">(" : ",")}\n");
        }

        text.Append("        this IServiceCollection services)\n");
        foreach (var receiver in receivers)
        {
            text.Append($"        where {receiver.Parameter} : class, {receiver.Interface}\n");
        }

        text.Append("    {\n");
        text.Append("        ArgumentNullException.ThrowIfNull(services);\n\n");
        foreach (var receiver in receivers)
        {
            text.Append($"        services.AddTransient<{receiver.Interface}, {receiver.Parameter}>();\n");
        }

        text.Append("\n        return services;\n");
        text.Append("    }\n");
        text.Append("}\n");
        return text.ToString();
    }

    /// <summary>
    /// The dispatcher a host mounts to receive every webhook and callback the document declares, or
    /// <c>null</c> when it declares neither. One entry point answers both halves: a webhook by the
    /// name the provider sends, and a callback by the verb and route the server delivers to. One
    /// switch case per delivery names the interface and the payload it is read as, so a name the
    /// document does not declare falls through to a value rather than an exception, and a declared
    /// one is deserialized through the generated context rather than by reflection.
    /// </summary>
    private static string? ReceiverDispatcherFile(
        CodeGenSettings settings,
        IReadOnlyList<Delivery>? receivers)
    {
        if (receivers is not { Count: > 0 })
        {
            return null;
        }

        var text = new StringBuilder();
        DispatcherHeader(text, settings);
        DispatchMethod(text, settings);
        WebhookCases(text, receivers.Where(static delivery => delivery.Webhook is not null).ToList());
        CallbackCases(text, receivers.Where(static delivery => delivery.Webhook is null).ToList());
        DeliverMethod(text, settings);
        AcceptsMethod(text);
        text.Append("}\n");
        return text.ToString();
    }

    /// <summary>The dispatcher's usings, docs, class and the constructor a host passes its container to.</summary>
    private static void DispatcherHeader(StringBuilder text, CodeGenSettings settings)
    {
        text.Append("using System.Text.Json;\n\n");

        // The interfaces and the payloads they take live in the contracts project of a split run, so
        // the client names that namespace once here rather than on every case below.
        if (!string.Equals(settings.Namespace, settings.ContractsNamespace, StringComparison.Ordinal))
        {
            text.Append($"using {settings.ContractsNamespace};\n\n");
        }

        text.Append($"namespace {settings.Namespace};\n\n");
        text.Append("/// <summary>\n");
        text.Append("/// Delivers a webhook or a callback the server sends to the receiver a host registered for\n");
        text.Append("/// it, so one endpoint serves every delivery the document declares instead of one route per\n");
        text.Append("/// webhook and one per callback.\n");
        text.Append("/// </summary>\n");
        text.Append("/// <remarks>\n");
        text.Append("/// A delivery naming something the document does not declare, or carrying a media type the\n");
        text.Append("/// delivery does not, is answered as a <see cref=\"ReceiverResult.Unknown(string)\"/> or a\n");
        text.Append("/// <see cref=\"ReceiverResult.Refused(string)\"/> rather than thrown, so the host can answer it\n");
        text.Append("/// with a status code of its own.\n");
        text.Append("/// </remarks>\n");
        text.Append($"public sealed class {settings.ServiceName}ReceiverDispatcher\n");
        text.Append("{\n");
        text.Append("    private readonly IServiceProvider _services;\n\n");
        text.Append("    /// <summary>Creates the dispatcher over the container the receivers were registered on.</summary>\n");
        text.Append("    /// <param name=\"services\">The provider that holds one receiver per declared delivery.</param>\n");
        text.Append(
            "    /// <exception cref=\"ArgumentNullException\"><paramref name=\"services\"/> is " +
            "<see langword=\"null\"/>.</exception>\n");
        text.Append($"    public {settings.ServiceName}ReceiverDispatcher(IServiceProvider services)\n");
        text.Append("    {\n");
        text.Append("        ArgumentNullException.ThrowIfNull(services);\n");
        text.Append("        _services = services;\n");
        text.Append("    }\n\n");
    }

    /// <summary>The one entry point, which reads a delivery as a webhook or as a callback route.</summary>
    private static void DispatchMethod(StringBuilder text, CodeGenSettings settings)
    {
        text.Append("    /// <summary>\n");
        text.Append("    /// Hands <paramref name=\"payload\"/> to the receiver the document declares for the\n");
        text.Append("    /// delivery, reading the body as the payload that delivery sends.\n");
        text.Append("    /// </summary>\n");
        text.Append("    /// <param name=\"webhook\">\n");
        text.Append("    /// The webhook's key, as the document writes it under <c>webhooks</c>, or\n");
        text.Append("    /// <see langword=\"null\"/> when the delivery is a callback.\n");
        text.Append("    /// </param>\n");
        text.Append("    /// <param name=\"verb\">\n");
        text.Append("    /// The HTTP method of the request the server made to a callback's route, or\n");
        text.Append("    /// <see langword=\"null\"/> when the delivery is a webhook.\n");
        text.Append("    /// </param>\n");
        text.Append("    /// <param name=\"route\">\n");
        text.Append("    /// The route a callback declares, as the constant beside the operation names it, or\n");
        text.Append("    /// <see langword=\"null\"/> when the delivery is a webhook.\n");
        text.Append("    /// </param>\n");
        text.Append("    /// <param name=\"contentType\">\n");
        text.Append("    /// The delivery's <c>Content-Type</c>, compared to the media types the delivery declares.\n");
        text.Append("    /// </param>\n");
        text.Append("    /// <param name=\"payload\">The delivered body.</param>\n");
        text.Append("    /// <param name=\"cancellationToken\">A token that cancels the delivery before it starts.</param>\n");
        text.Append("    /// <returns>\n");
        text.Append("    /// <see cref=\"ReceiverResult.Received(string)\"/> when the receiver read the delivery,\n");
        text.Append("    /// <see cref=\"ReceiverResult.Refused(string)\"/> when the delivery does not declare the\n");
        text.Append("    /// request's media type, or <see cref=\"ReceiverResult.Unknown(string)\"/> when the document\n");
        text.Append("    /// declares no delivery by that name or route.\n");
        text.Append("    /// </returns>\n");
        text.Append("    /// <exception cref=\"ArgumentException\">\n");
        text.Append("    /// The delivery names neither a webhook, nor the verb and route of a callback.\n");
        text.Append("    /// </exception>\n");
        text.Append("    /// <exception cref=\"InvalidOperationException\">\n");
        text.Append("    /// The document declares the delivery but no receiver is registered for it.\n");
        text.Append("    /// </exception>\n");
        text.Append("    /// <exception cref=\"JsonException\">The delivery carries no body.</exception>\n");
        text.Append("    public Task<ReceiverResult> DispatchAsync(\n");
        text.Append("        string? webhook,\n");
        text.Append("        string? verb,\n");
        text.Append("        string? route,\n");
        text.Append("        string? contentType,\n");
        text.Append("        JsonElement payload,\n");
        text.Append("        CancellationToken cancellationToken = default)\n");
        text.Append("    {\n");
        text.Append("        cancellationToken.ThrowIfCancellationRequested();\n\n");
        text.Append("        if (webhook is not null)\n");
        text.Append("        {\n");
        text.Append("            return DispatchWebhook(webhook, contentType, payload);\n");
        text.Append("        }\n\n");
        text.Append("        if (verb is not null && route is not null)\n");
        text.Append("        {\n");
        text.Append("            return DispatchCallback(verb, route, contentType, payload);\n");
        text.Append("        }\n\n");
        text.Append("        throw new ArgumentException(\n");
        text.Append("            \"A delivery names either a webhook, or the verb and route of a callback.\");\n");
        text.Append("    }\n\n");
    }

    /// <summary>The webhook half: a case per declared webhook, and the value a miss answers.</summary>
    private static void WebhookCases(StringBuilder text, IReadOnlyList<Delivery> receivers)
    {
        text.Append("    /// <summary>\n");
        text.Append("    /// Hands <paramref name=\"payload\"/> to the receiver registered for\n");
        text.Append("    /// <paramref name=\"webhook\"/>, reading the body as the payload that webhook sends.\n");
        text.Append("    /// </summary>\n");
        text.Append("    /// <param name=\"webhook\">The webhook's key, as the document writes it.</param>\n");
        text.Append("    /// <param name=\"contentType\">The delivery's <c>Content-Type</c>.</param>\n");
        text.Append("    /// <param name=\"payload\">The delivered body.</param>\n");
        text.Append("    /// <returns>The delivered, refused or missed result.</returns>\n");
        text.Append("    private Task<ReceiverResult> DispatchWebhook(\n");
        text.Append("        string webhook,\n");
        text.Append("        string? contentType,\n");
        text.Append("        JsonElement payload)\n");
        text.Append("    {\n");
        if (receivers.Count == 0)
        {
            text.Append("        return Task.FromResult(ReceiverResult.Unknown(webhook));\n");
        }
        else
        {
            text.Append("        switch (webhook)\n");
            text.Append("        {\n");
            foreach (var receiver in receivers)
            {
                text.Append($"            case \"{Literal(receiver.Webhook!)}\":\n");
                text.Append($"                return Accepts(contentType, {MediaTypeLiteral(receiver)})\n");
                text.Append($"                    ? Deliver<{receiver.Interface}, {receiver.PayloadType}>(\n");
                text.Append("                        webhook,\n");
                text.Append("                        payload,\n");
                text.Append("                        static (receiver, model) => receiver.Receive(model))\n");
                text.Append("                    : Task.FromResult(ReceiverResult.Refused(webhook));\n");
            }

            text.Append("            default:\n");
            text.Append("                return Task.FromResult(ReceiverResult.Unknown(webhook));\n");
            text.Append("        }\n");
        }

        text.Append("    }\n\n");
    }

    /// <summary>
    /// The callback half: a case per declared route, keyed by the verb the server used, and the value
    /// a route or verb the document does not declare answers.
    /// </summary>
    private static void CallbackCases(StringBuilder text, IReadOnlyList<Delivery> receivers)
    {
        text.Append("    /// <summary>\n");
        text.Append("    /// Hands <paramref name=\"payload\"/> to the receiver registered for the route\n");
        text.Append("    /// <paramref name=\"route\"/> under <paramref name=\"verb\"/>, so a callback the server makes\n");
        text.Append("    /// reaches the host the way a webhook does.\n");
        text.Append("    /// </summary>\n");
        text.Append("    /// <param name=\"verb\">The HTTP method of the request the server made.</param>\n");
        text.Append("    /// <param name=\"route\">The route the callback declares.</param>\n");
        text.Append("    /// <param name=\"contentType\">The delivery's <c>Content-Type</c>.</param>\n");
        text.Append("    /// <param name=\"payload\">The delivered body.</param>\n");
        text.Append("    /// <returns>The delivered, refused or missed result.</returns>\n");
        text.Append("    private Task<ReceiverResult> DispatchCallback(\n");
        text.Append("        string verb,\n");
        text.Append("        string route,\n");
        text.Append("        string? contentType,\n");
        text.Append("        JsonElement payload)\n");
        text.Append("    {\n");
        text.Append("        var method = verb.ToUpperInvariant();\n");
        text.Append("        var call = method + \" \" + route;\n\n");
        if (receivers.Count == 0)
        {
            text.Append("        return Task.FromResult(ReceiverResult.Unknown(call));\n");
        }
        else
        {
            text.Append("        switch ((method, route))\n");
            text.Append("        {\n");
            foreach (var receiver in receivers)
            {
                text.Append($"            case (\"{Literal(receiver.Verb!)}\", \"{Literal(receiver.Route!)}\"):\n");
                text.Append($"                return Accepts(contentType, {MediaTypeLiteral(receiver)})\n");
                text.Append($"                    ? Deliver<{receiver.Interface}, {receiver.PayloadType}>(\n");
                text.Append("                        call,\n");
                text.Append("                        payload,\n");
                text.Append("                        static (receiver, model) => receiver.Receive(model))\n");
                text.Append("                    : Task.FromResult(ReceiverResult.Refused(call));\n");
            }

            text.Append("            default:\n");
            text.Append("                return Task.FromResult(ReceiverResult.Unknown(call));\n");
            text.Append("        }\n");
        }

        text.Append("    }\n\n");
    }

    /// <summary>The call every case reads alike, over the context the build generates.</summary>
    private static void DeliverMethod(StringBuilder text, CodeGenSettings settings)
    {
        text.Append("    /// <summary>\n");
        text.Append("    /// Resolves the receiver one delivery was registered with and hands it the body, so every\n");
        text.Append("    /// case above reads the same: the payload comes from the generated context rather than from\n");
        text.Append("    /// reflection, so a trimmed or AOT-published host still reads the delivery.\n");
        text.Append("    /// </summary>\n");
        text.Append("    /// <typeparam name=\"TReceiver\">The interface the receiver implements.</typeparam>\n");
        text.Append("    /// <typeparam name=\"TPayload\">The type the delivery is read as.</typeparam>\n");
        text.Append("    /// <param name=\"delivery\">The webhook name or callback call the delivery named.</param>\n");
        text.Append("    /// <param name=\"payload\">The delivered body.</param>\n");
        text.Append("    /// <param name=\"receive\">The call that hands the payload to the receiver.</param>\n");
        text.Append("    /// <returns>The delivered result.</returns>\n");
        text.Append("    private Task<ReceiverResult> Deliver<TReceiver, TPayload>(\n");
        text.Append("        string delivery,\n");
        text.Append("        JsonElement payload,\n");
        text.Append("        Action<TReceiver, TPayload> receive)\n");
        text.Append("        where TReceiver : class\n");
        text.Append("    {\n");
        text.Append("        if (_services.GetService(typeof(TReceiver)) is not TReceiver receiver)\n");
        text.Append("        {\n");
        text.Append("            throw new InvalidOperationException(\n");
        text.Append("                $\"The document declares the {delivery} delivery, but no receiver is registered for it.\");\n");
        text.Append("        }\n\n");
        text.Append($"        var model = JsonSerializer.Deserialize(payload, {settings.ServiceName}Json.TypeInfo<TPayload>())\n");
        text.Append("            ?? throw new JsonException($\"The {delivery} delivery carries no body.\");\n");
        text.Append("        receive(receiver, model);\n");
        text.Append("        return Task.FromResult(ReceiverResult.Received(delivery));\n");
        text.Append("    }\n");
    }

    /// <summary>Whether a delivery's content type is one it declares, before its body is read.</summary>
    private static void AcceptsMethod(StringBuilder text)
    {
        text.Append("\n");
        text.Append("    /// <summary>\n");
        text.Append("    /// True when the request's content type is one the delivery declares, so a body written in\n");
        text.Append("    /// another representation is refused instead of read as JSON it does not claim to be.\n");
        text.Append("    /// </summary>\n");
        text.Append("    /// <param name=\"contentType\">\n");
        text.Append("    /// The request's <c>Content-Type</c>, or <see langword=\"null\"/> when the host carries none.\n");
        text.Append("    /// </param>\n");
        text.Append("    /// <param name=\"declared\">The media types the delivery's document declares.</param>\n");
        text.Append("    /// <returns>True when the type is declared and the body can be read.</returns>\n");
        text.Append("    private static bool Accepts(string? contentType, string[] declared)\n");
        text.Append("    {\n");
        text.Append("        if (contentType is null)\n");
        text.Append("        {\n");
        text.Append("            return false;\n");
        text.Append("        }\n\n");
        text.Append("        var offered = contentType.Split(';')[0].Trim();\n");
        text.Append("        foreach (var type in declared)\n");
        text.Append("        {\n");
        text.Append("            if (string.Equals(\n");
        text.Append("                    type.Split(';')[0].Trim(),\n");
        text.Append("                    offered,\n");
        text.Append("                    StringComparison.OrdinalIgnoreCase))\n");
        text.Append("            {\n");
        text.Append("                return true;\n");
        text.Append("            }\n");
        text.Append("        }\n\n");
        text.Append("        return false;\n");
        text.Append("    }\n");
    }

    /// <summary>
    /// The value a dispatched delivery comes to, written beside the dispatcher: the delivery it named
    /// and whether a receiver read it, as a value so a host can answer a delivery it does not know,
    /// or cannot read, with a status code instead of an exception.
    /// </summary>
    private static string ReceiverResultFile(CodeGenSettings settings) =>
        ReceiverResult.Replace("{{sdkNamespace}}", settings.Namespace, StringComparison.Ordinal);

    /// <summary>The name the dispatch result is written under, in the client's transport folder.</summary>
    private const string ReceiverResultFileName = "ReceiverResult.cs";

    private const string ReceiverResult = """
        namespace {{sdkNamespace}};

        /// <summary>
        /// What a dispatched delivery came to: the webhook or callback it named and whether a
        /// receiver read it.
        /// </summary>
        /// <remarks>
        /// A delivery naming something the document does not declare, or carrying a media type that
        /// delivery does not, is a value rather than an exception, so a host can answer it with a
        /// status code of its own.
        /// </remarks>
        public readonly record struct ReceiverResult
        {
            private ReceiverResult(string delivery, Outcome outcome)
            {
                Delivery = delivery;
                Status = outcome;
            }

            /// <summary>What became of a delivery.</summary>
            public enum Outcome
            {
                /// <summary>The receiver registered for the delivery read it.</summary>
                Delivered,

                /// <summary>The document declares no delivery by that name or route.</summary>
                Unknown,

                /// <summary>The delivery declares no such media type for its body.</summary>
                Refused,
            }

            /// <summary>
            /// The delivery that was dispatched: a webhook's key as the document writes it under
            /// <c>webhooks</c>, or a callback's verb and route as <c>POST /route</c> reads.
            /// </summary>
            public string Delivery { get; }

            /// <summary>What became of the delivery.</summary>
            public Outcome Status { get; }

            /// <summary>True when the receiver registered for the delivery read it.</summary>
            public bool Delivered => Status == Outcome.Delivered;

            /// <summary>
            /// Answers that the receiver the document declares for <paramref name="delivery"/> read it.
            /// </summary>
            /// <param name="delivery">The delivery that was dispatched.</param>
            /// <returns>The delivered result.</returns>
            public static ReceiverResult Received(string delivery) => new(delivery, Outcome.Delivered);

            /// <summary>Answers that the document declares no delivery by the name the request carried.</summary>
            /// <param name="delivery">The delivery that was dispatched.</param>
            /// <returns>The missed result.</returns>
            public static ReceiverResult Unknown(string delivery) => new(delivery, Outcome.Unknown);

            /// <summary>Answers that the delivery declares no such media type for its body.</summary>
            /// <param name="delivery">The delivery that was dispatched.</param>
            /// <returns>The refused result.</returns>
            public static ReceiverResult Refused(string delivery) => new(delivery, Outcome.Refused);
        }
        """;

    /// <summary>One scheme's nested class, documented with the name and type the document writes.</summary>
    private static CodeWriter SchemeClass(CodeWriter writer, string name, SecurityScheme scheme) =>
        writer
            .WithLine($"/// <summary>The <c>{Naming.Xml(scheme.Name)}</c> scheme: {Naming.Xml(scheme.Type)}.</summary>")
            .WithBlock($"public static class {name}", body => SchemeFields(body, scheme));

    /// <summary>
    /// A scheme's members: the two single-valued details when the document states them, the
    /// deprecation when it marks the scheme so, and every flow's endpoints and scopes.
    /// </summary>
    private static CodeWriter SchemeFields(CodeWriter body, SecurityScheme scheme)
    {
        var described = Constant(
            Constant(
                body,
                "BearerFormat",
                "The <c>bearerFormat</c> the document names.",
                scheme.BearerFormat),
            "OpenIdConnectUrl",
            "The <c>openIdConnectUrl</c> the document names.",
            scheme.OpenIdConnectUrl);
        if (scheme.Deprecated)
        {
            described = described
                .WithLine("/// <summary>The document marks the scheme <c>deprecated</c>.</summary>")
                .WithLine("public const bool Deprecated = true;");
        }

        return scheme.Flows.Aggregate(described, FlowFields);
    }

    /// <summary>One flow's endpoints, then one member per scope carrying the scope's wire name.</summary>
    private static CodeWriter FlowFields(CodeWriter body, SecurityFlow flow)
    {
        var stem = Naming.Pascal(flow.Name);
        var summary = FlowSummary(flow);
        (string Keyword, string? Url)[] endpoints =
        [
            ("authorizationUrl", flow.AuthorizationUrl),
            ("deviceAuthorizationUrl", flow.DeviceAuthorizationUrl),
            ("tokenUrl", flow.TokenUrl),
            ("refreshUrl", flow.RefreshUrl),
        ];

        var described = endpoints.Aggregate(
            body,
            (writer, endpoint) => Constant(
                writer,
                EndpointName(stem, endpoint.Keyword),
                $"{summary} flow's <c>{endpoint.Keyword}</c>.",
                endpoint.Url));

        var used = new HashSet<string>(StringComparer.Ordinal);
        return flow.Scopes.Aggregate(
            described,
            (writer, scope) => Constant(
                writer,
                Unique(stem + "Scope" + Naming.Pascal(scope.Name), used),
                $"{summary} flow's scope <c>{Naming.Xml(scope.Name)}</c>"
                    + ScopeDescription(scope),
                scope.Name));
    }

    /// <summary>
    /// An endpoint member's name: the keyword's own name when it already begins with the flow's
    /// stem, so 3.2's device flow declares <c>DeviceAuthorizationUrl</c> instead of naming itself
    /// twice, and the flow's stem in front of it otherwise.
    /// </summary>
    private static string EndpointName(string stem, string keyword)
    {
        var name = Naming.Pascal(keyword);
        return name.StartsWith(stem, StringComparison.Ordinal) ? name : stem + name;
    }

    /// <summary>A flow as a doc comment names it, so every member of one flow reads alike.</summary>
    private static string FlowSummary(SecurityFlow flow) => $"The <c>{Naming.Xml(flow.Name)}</c>";

    /// <summary>The prose a scope carries, as the sentence that follows the scope's name.</summary>
    private static string ScopeDescription(SecurityScope scope) =>
        scope.Description.Length > 0
            ? $": {Naming.Xml(scope.Description).TrimEnd('.')}."
            : ".";

    /// <summary>One string-answering detail as a documented constant, or nothing when unstated.</summary>
    private static CodeWriter Constant(CodeWriter body, string name, string summary, string? value) =>
        value is { Length: > 0 }
            ? body
                .WithLine($"/// <summary>{summary}</summary>")
                .WithLine($"public const string {name} = \"{Naming.Literal(value)}\";")
            : body;

    /// <summary>
    /// The first name the stem gives, stepped past a name another member already took, so two
    /// scheme, flow or scope names that read the same still declare two members.
    /// </summary>
    private static string Unique(string stem, HashSet<string> used)
    {
        if (used.Add(stem))
        {
            return stem;
        }

        var suffix = 2;
        while (!used.Add(stem + suffix.ToString(CultureInfo.InvariantCulture)))
        {
            suffix++;
        }

        return stem + suffix.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The binary response send the scaffold writes by default: the body is handed back unread, so a
    /// caller copies a large download to disk as it arrives instead of the client holding it whole.
    /// The stream owns the response it came from, so disposing the body closes the exchange, and a
    /// failed response still answers an envelope with the status, headers and error text.
    /// </summary>
    private const string StreamBinarySend = """
            /// <summary>
            /// Sends the request and returns the body without reading it: the transport stops after
            /// the headers, the option the plan recorded, so a caller copies a large download as it
            /// arrives rather than the client buffering it whole. The envelope owns the body, so
            /// disposing the envelope closes the response and returns its connection; a failed
            /// response carries status, headers and <see cref="ApiResponse.Error"/> instead of a
            /// body.
            /// </summary>
            private async Task<ApiResponse<Stream>> SendStreamEnvelopeAsync(
                HttpRequestMessage request,
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                var response = await _httpClient
                    .SendAsync(request, completion, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    using (response)
                    {
                        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                        return new ApiResponse<Stream>(
                            Stream.Null,
                            response.StatusCode,
                            CollectHeaders(response),
                            ApiError.Read(response.StatusCode, request.RequestUri, body),
                            request.RequestUri);
                    }
                }

                try
                {
                    var payload = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    return new ApiResponse<Stream>(
                        new ResponseStream(payload, response),
                        response.StatusCode,
                        CollectHeaders(response),
                        requestUri: request.RequestUri);
                }
                catch
                {
                    response.Dispose();
                    throw;
                }
            }

            /// <summary>
            /// The response body as a stream that owns the exchange it came from, so disposing the body
            /// closes the response and returns its connection instead of leaving one open behind a
            /// stream nobody still holds.
            /// </summary>
            private sealed class ResponseStream : Stream
            {
                private readonly Stream _inner;
                private readonly HttpResponseMessage _response;

                public ResponseStream(Stream inner, HttpResponseMessage response)
                {
                    _inner = inner;
                    _response = response;
                }

                public override bool CanRead => _inner.CanRead;

                public override bool CanSeek => _inner.CanSeek;

                public override bool CanWrite => false;

                public override long Length => _inner.Length;

                public override long Position
                {
                    get => _inner.Position;
                    set => _inner.Position = value;
                }

                public override void Flush() => _inner.Flush();

                public override int Read(byte[] buffer, int offset, int count) =>
                    _inner.Read(buffer, offset, count);

                public override Task<int> ReadAsync(
                    byte[] buffer,
                    int offset,
                    int count,
                    CancellationToken cancellationToken) =>
                    _inner.ReadAsync(buffer, offset, count, cancellationToken);

                public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

                public override void SetLength(long value) => throw new NotSupportedException();

                public override void Write(byte[] buffer, int offset, int count) =>
                    throw new NotSupportedException();

                protected override void Dispose(bool disposing)
                {
                    if (disposing)
                    {
                        _inner.Dispose();
                        _response.Dispose();
                    }

                    base.Dispose(disposing);
                }
            }
        """;

    /// <summary>
    /// The binary leave the scaffold writes for a run that asks for buffered bodies: the whole
    /// response is read into a <c>byte[]</c> before the method returns, so the caller needs no using
    /// block and pays the memory a large download costs.
    /// </summary>
    private const string BytesBinarySend = """
            /// <summary>
            /// Sends the request and returns its body as one byte array, which the client reads whole
            /// before answering. A failed response carries status, headers and
            /// <see cref="ApiResponse.Error"/> instead of a body.
            /// </summary>
            private async Task<ApiResponse<byte[]>> SendBytesEnvelopeAsync(
                HttpRequestMessage request,
                HttpCompletionOption completion,
                CancellationToken cancellationToken)
            {
                using var response = await _httpClient
                    .SendAsync(request, completion, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    return new ApiResponse<byte[]>(
                        [],
                        response.StatusCode,
                        CollectHeaders(response),
                        ApiError.Read(response.StatusCode, request.RequestUri, body),
                        request.RequestUri);
                }

                var payload = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                return new ApiResponse<byte[]>(payload, response.StatusCode, CollectHeaders(response), requestUri: request.RequestUri);
            }
        """;
}