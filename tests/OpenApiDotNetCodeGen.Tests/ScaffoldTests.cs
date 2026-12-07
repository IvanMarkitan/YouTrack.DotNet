using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the scaffold pass that turns a generated tree into a buildable project pair.</summary>
public sealed class ScaffoldTests
{
    [Fact]
    public void Generate_ScaffoldsTheProjectPairAndTheRuntime()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var contracts = Path.Combine(root, "Acme.Contracts");
            var options = new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
                PackageVersion = "2.3.4",
                PackageAuthor = "AcmeTeam",
                PackageCopyrightHolder = "Acme Team",
                PackageUrl = Option<string>.Some("https://example.test/acme"),
                PackageTags = Option<string>.Some("acme;client"),
                PackageLicense = Option<string>.Some("Apache-2.0"),
                PackageDescription = "Typed client for the Acme API.",
                PackageContractsDescription = "Models for the Acme client.",
                PackageReadme = Option<string>.Some(string.Empty),
                PackageIcon = Option<string>.Some(string.Empty),
            };

            var result = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(9, result.ScaffoldedFiles.Count);
            Assert.Empty(result.KeptScaffoldFiles);
            Assert.DoesNotContain(
                result.Warnings,
                warning => warning.Contains("scaffold", StringComparison.OrdinalIgnoreCase));

            var sdkProject = File.ReadAllText(Path.Combine(sdk, "Acme.Sdk.csproj"));
            Assert.Contains("<AssemblyName>Acme.Sdk</AssemblyName>", sdkProject);
            Assert.Contains("<RootNamespace>Acme.Sdk</RootNamespace>", sdkProject);
            Assert.Contains("<IsTrimmable>true</IsTrimmable>", sdkProject);
            Assert.Contains("<IsAotCompatible>true</IsAotCompatible>", sdkProject);
            Assert.Contains("<EnableNETAnalyzers>true</EnableNETAnalyzers>", sdkProject);
            Assert.Contains("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>", sdkProject);
            Assert.Contains("<PackageId>Acme.Sdk</PackageId>", sdkProject);
            Assert.Contains("<Version>2.3.4</Version>", sdkProject);
            Assert.Contains("<Authors>AcmeTeam</Authors>", sdkProject);
            Assert.Contains("<Description>Typed client for the Acme API.</Description>", sdkProject);
            Assert.Contains("<PackageTags>acme;client;rest;api;httpclient</PackageTags>", sdkProject);
            Assert.Contains("<PackageLicenseExpression>Apache-2.0</PackageLicenseExpression>", sdkProject);
            Assert.Contains(
                "<PackageProjectUrl>https://example.test/acme</PackageProjectUrl>",
                sdkProject);
            Assert.Contains(
                "<ProjectReference Include=\"..\\Acme.Contracts\\Acme.Contracts.csproj\" />",
                sdkProject);
            Assert.Contains("Microsoft.Extensions.Http", sdkProject);
            Assert.DoesNotContain("Microsoft.Extensions.Http.Resilience", sdkProject);
            Assert.Contains(
                "<Copyright>Copyright (c) 2026 Acme Team</Copyright>",
                sdkProject);
            Assert.DoesNotContain("<PackageReadmeFile>", sdkProject);
            Assert.DoesNotContain("<PackageIcon>", sdkProject);
            Assert.DoesNotContain("<None Include", sdkProject);

            var contractsProject = File.ReadAllText(Path.Combine(contracts, "Acme.Contracts.csproj"));
            Assert.Contains(
                "<Description>Models for the Acme client.</Description>",
                contractsProject);
            Assert.Contains("<PackageId>Acme.Contracts</PackageId>", contractsProject);
            Assert.Contains("<IsTrimmable>true</IsTrimmable>", contractsProject);
            Assert.Contains("<IsAotCompatible>true</IsAotCompatible>", contractsProject);
            Assert.Contains("<EnableNETAnalyzers>true</EnableNETAnalyzers>", contractsProject);
            Assert.Contains("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>", contractsProject);
            Assert.Contains("<PackageTags>acme;client;contracts;models</PackageTags>", contractsProject);
            Assert.DoesNotContain("<ProjectReference", contractsProject);
            Assert.DoesNotContain("Microsoft.Extensions.Http", contractsProject);

            var client = File.ReadAllText(Path.Combine(sdk, "AcmeClient.cs"));
            Assert.Contains("namespace Acme.Sdk;", client);
            Assert.Contains("public sealed partial class AcmeClient : IAcmeApi", client);
            Assert.DoesNotContain("IDisposable", client, StringComparison.Ordinal);
            Assert.DoesNotContain("new HttpClient(", client, StringComparison.Ordinal);
            Assert.Contains("DefaultBaseUrl = new(\"https://acme.test/api/\");", client);
            Assert.DoesNotContain("YouTrack", client, StringComparison.Ordinal);

            Assert.True(File.Exists(Path.Combine(sdk, "Transport", "ApiResponse.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "Transport", "ApiError.cs")));
            Assert.False(File.Exists(Path.Combine(sdk, "AcmeApiException.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "AcmeJson.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "AcmeServiceCollectionExtensions.cs")));

            // The credential belongs to a handler this registration builds on the client's pipeline, not
            // to the client's default headers and not to a container-wide handler type that a second
            // registration would overwrite.
            var registration = File.ReadAllText(Path.Combine(sdk, "AcmeServiceCollectionExtensions.cs"));
            Assert.DoesNotContain("AddStandardResilienceHandler", registration, StringComparison.Ordinal);
            Assert.DoesNotContain("DefaultRequestHeaders", registration, StringComparison.Ordinal);
            Assert.DoesNotContain("AddTransient<AcmeBearerTokenHandler>", registration, StringComparison.Ordinal);
            Assert.Contains(
                ".AddHttpMessageHandler(() => new AcmeBearerTokenHandler(permanentToken));",
                registration,
                StringComparison.Ordinal);

            var handler = File.ReadAllText(
                Path.Combine(sdk, "Transport", "AcmeBearerTokenHandler.cs"));
            Assert.Contains(
                "public sealed class AcmeBearerTokenHandler : DelegatingHandler",
                handler);
            Assert.Contains(
                "request.Headers.Authorization = new AuthenticationHeaderValue(\"Bearer\", _permanentToken);",
                handler);
            Assert.False(File.Exists(Path.Combine(sdk, "AcmeDiscriminatorConverterFactory.cs")));
            Assert.False(File.Exists(Path.Combine(contracts, "AcmeDiscriminatorAttribute.cs")));

            // The runtime hands polymorphism to System.Text.Json, so the discriminator may sit
            // anywhere in the object and no converter reads attributes by reflection.
            var json = File.ReadAllText(Path.Combine(sdk, "AcmeJson.cs"));
            Assert.Contains("AllowOutOfOrderMetadataProperties = true", json);
            Assert.DoesNotContain("Discriminator", json, StringComparison.Ordinal);

            // The metadata is generated and the client asks the runtime for it by type, so a
            // trimmed or AOT-published build never resolves a model by reflection.
            Assert.Contains("TypeInfoResolver = AcmeJsonContext.Default,", json, StringComparison.Ordinal);
            Assert.Contains(
                "internal static JsonTypeInfo<T> TypeInfo<T>() =>",
                json,
                StringComparison.Ordinal);
            Assert.Contains(
                "JsonSerializer.Deserialize<T>(envelope.Payload, AcmeJson.TypeInfo<T>())",
                client,
                StringComparison.Ordinal);
            Assert.DoesNotContain("SerializerOptions", client, StringComparison.Ordinal);

            // Every model the client reads or writes is listed, the array element with the list
            // System.Text.Json builds for it.
            var context = File.ReadAllText(
                Path.Combine(sdk, "Features", "Shared", "AcmeJsonContext.cs"));
            Assert.Contains("[JsonSerializable(typeof(Contracts.Doc))]", context, StringComparison.Ordinal);
            Assert.Contains(
                "[JsonSerializable(typeof(List<Contracts.Doc>))]",
                context,
                StringComparison.Ordinal);
            Assert.Contains(
                "internal partial class AcmeJsonContext : JsonSerializerContext;",
                context,
                StringComparison.Ordinal);

            // The solution sits beside the pair, is named after the SDK project, and lists both
            // projects the pass wrote with the relative paths a solution file reads.
            var solutionPath = Path.Combine(root, "Acme.Sdk.slnx");
            Assert.Equal(solutionPath, result.SolutionFile);
            Assert.Equal(
                "<Solution>\r\n" +
                "  <Project Path=\"Acme.Contracts/Acme.Contracts.csproj\" />\r\n" +
                "  <Project Path=\"Acme.Sdk/Acme.Sdk.csproj\" />\r\n" +
                "</Solution>\r\n",
                File.ReadAllText(solutionPath));

            var again = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, again.Status);
            Assert.Empty(again.ScaffoldedFiles);
            Assert.Equal(9, again.KeptScaffoldFiles.Count);
            Assert.Equal(solutionPath, again.SolutionFile);
            Assert.Equal(client, File.ReadAllText(Path.Combine(sdk, "AcmeClient.cs")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_EmitsAFailureSurfaceWithTheHeadersAndTheParsedError()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var contracts = Path.Combine(root, "Acme.Contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // A failure is an envelope, not a throw: the headers travel on every response and a
            // non-2xx status fills Error with the body parsed as JSON, so no exception type is
            // emitted beside them.
            var envelope = File.ReadAllText(Path.Combine(sdk, "Transport", "ApiResponse.cs"));
            Assert.Contains("public IReadOnlyDictionary<string, string> Headers { get; }", envelope);
            Assert.Contains("public ApiError? Error { get; }", envelope);
            Assert.Contains("public bool IsSuccess => (int)StatusCode is >= 200 and < 300;", envelope);
            Assert.Contains("public sealed class ApiResponse<T> : ApiResponse, IDisposable", envelope);
            Assert.Contains("public void Dispose()", envelope);

            var error = File.ReadAllText(Path.Combine(sdk, "Transport", "ApiError.cs"));
            Assert.Contains(
                "public sealed record ApiError(HttpStatusCode StatusCode, Uri? RequestUri, string Body)",
                error);
            Assert.Contains("public JsonElement? Content { get; init; }", error);
            Assert.Contains("public static ApiError Read(HttpStatusCode statusCode", error);

            Assert.Empty(Directory.GetFiles(sdk, "*ApiException*.cs", SearchOption.AllDirectories));
            Assert.Empty(Directory.GetFiles(contracts, "*ApiException*.cs", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesEveryFileTwoSpaceProjectFilesAndCrlfLines()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var contracts = Path.Combine(root, "Acme.Contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // .editorconfig indents project files by two and ends every line with CRLF, so neither a
            // scaffolded file nor an emitted one leaves anything for an editor to rewrite.
            const string PropertyGroup = "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n\r\n  <PropertyGroup>\r\n    <TargetFramework>net10.0</TargetFramework>\r\n";

            var sdkProject = File.ReadAllText(Path.Combine(sdk, "Acme.Sdk.csproj"));
            var contractsProject = File.ReadAllText(Path.Combine(contracts, "Acme.Contracts.csproj"));
            Assert.Contains(PropertyGroup, sdkProject);
            Assert.Contains(PropertyGroup, contractsProject);
            Assert.Contains("\r\n  <ItemGroup>\r\n    <ProjectReference ", sdkProject);
            EndsEveryLineWithCrlf(sdkProject);
            EndsEveryLineWithCrlf(contractsProject);
            EndsEveryLineWithCrlf(File.ReadAllText(Path.Combine(sdk, "Transport", "ApiResponse.cs")));
            EndsEveryLineWithCrlf(File.ReadAllText(Path.Combine(root, "Acme.Sdk.slnx")));
            EndsEveryLineWithCrlf(File.ReadAllText(
                Directory.GetFiles(contracts, "Document.cs", SearchOption.AllDirectories).Single()));
            EndsEveryLineWithCrlf(File.ReadAllText(
                Directory.GetFiles(sdk, "DocumentsClient.cs", SearchOption.AllDirectories).Single()));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>True when the text uses CRLF throughout, so no bare LF reaches the file.</summary>
    private static void EndsEveryLineWithCrlf(string text) =>
        Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

    [Fact]
    public void Generate_ScaffoldsPlaceholderPackageMetadata()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "YouTrack.DotNet");
            var contracts = Path.Combine(root, "YouTrack.DotNet.Contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var sdkProject = File.ReadAllText(Path.Combine(sdk, "YouTrack.DotNet.csproj"));
            Assert.Contains("<PackageId>YouTrack.DotNet</PackageId>", sdkProject);
            Assert.Contains("<Version>0.0.0</Version>", sdkProject);
            Assert.Contains("<Authors>TODO: author</Authors>", sdkProject);
            Assert.Contains(
                "<Description>TODO: describe the YouTrack.DotNet package.</Description>",
                sdkProject);
            Assert.Contains(
                "<Copyright>Copyright (c) 2026 TODO: copyright holder</Copyright>",
                sdkProject);
            Assert.Contains("<PackageTags>TODO: package tags</PackageTags>", sdkProject);
            Assert.Contains("<PackageLicenseExpression>TODO: license</PackageLicenseExpression>", sdkProject);
            Assert.Contains("<PackageReadmeFile>README.md</PackageReadmeFile>", sdkProject);
            Assert.Contains("<PackageIcon>icon-128.png</PackageIcon>", sdkProject);
            Assert.Contains("<PackageProjectUrl>TODO: project URL</PackageProjectUrl>", sdkProject);
            Assert.Contains("<RepositoryUrl>TODO: project URL</RepositoryUrl>", sdkProject);
            Assert.Contains("<RepositoryType>git</RepositoryType>", sdkProject);
            Assert.Contains(
                "<None Include=\"README.md\" Pack=\"true\" PackagePath=\"README.md\" />",
                sdkProject);
            Assert.Contains(
                "<None Include=\"icon-128.png\" Pack=\"true\" PackagePath=\"icon-128.png\" />",
                sdkProject);

            var contractsProject = File.ReadAllText(
                Path.Combine(contracts, "YouTrack.DotNet.Contracts.csproj"));
            Assert.Contains("<PackageId>YouTrack.DotNet.Contracts</PackageId>", contractsProject);
            Assert.Contains("<Version>0.0.0</Version>", contractsProject);
            Assert.Contains("<Authors>TODO: author</Authors>", contractsProject);
            Assert.Contains(
                "<Description>TODO: describe the YouTrack.DotNet.Contracts package.</Description>",
                contractsProject);
            Assert.Contains("<PackageTags>TODO: package tags</PackageTags>", contractsProject);
            Assert.Contains(
                "<PackageLicenseExpression>TODO: license</PackageLicenseExpression>",
                contractsProject);
            Assert.Contains(
                "<PackageProjectUrl>TODO: project URL</PackageProjectUrl>",
                contractsProject);

            var client = File.ReadAllText(Path.Combine(sdk, "AcmeClient.cs"));
            Assert.Contains("DefaultBaseUrl = new(\"https://acme.test/api/\");", client);
            Assert.DoesNotContain("\n", client.Replace("\r\n", string.Empty, StringComparison.Ordinal));
            Assert.False(client.EndsWith('\n'));
            Assert.EndsWith("</Project>\r\n", File.ReadAllText(Path.Combine(sdk, "YouTrack.DotNet.csproj")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The copyright year is an input rather than a clock read, so two scaffolds of one document
    /// write the same bytes, and a run that pins another year writes that year.
    /// </summary>
    [Fact]
    public void Generate_PinsTheCopyrightYearRatherThanReadingTheClock()
    {
        var first = Scratch();
        var second = Scratch();
        var pinned = Scratch();
        try
        {
            GenerationOptions Options(string root, string? year) => new()
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = Path.Combine(root, "Acme.Sdk"),
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
                PackageCopyrightYear = year ?? GenerationOptions.DefaultPackageCopyrightYear,
            };

            foreach (var root in new[] { first, second })
            {
                Assert.Equal(GenerationStatus.Succeeded, CodeGenerator.Generate(Options(root, null)).Status);
            }

            var sdkProject = File.ReadAllText(Path.Combine(first, "Acme.Sdk", "Acme.Sdk.csproj"));
            Assert.Equal(
                sdkProject,
                File.ReadAllText(Path.Combine(second, "Acme.Sdk", "Acme.Sdk.csproj")));
            Assert.Contains(
                "<Copyright>Copyright (c) 2026 TODO: copyright holder</Copyright>",
                sdkProject);

            Assert.Equal(
                GenerationStatus.Succeeded,
                CodeGenerator.Generate(Options(pinned, "2031")).Status);
            Assert.Contains(
                "<Copyright>Copyright (c) 2031 TODO: copyright holder</Copyright>",
                File.ReadAllText(Path.Combine(pinned, "Acme.Sdk", "Acme.Sdk.csproj")));
        }
        finally
        {
            Directory.Delete(first, recursive: true);
            Directory.Delete(second, recursive: true);
            Directory.Delete(pinned, recursive: true);
        }
    }

    /// <summary>
    /// The icon item names its target in PackagePath, so the pack lands the file at the package
    /// root as icon-128.png whatever the source path is called, and PackageIcon still resolves.
    /// </summary>
    [Fact]
    public void Generate_PacksACustomIconUnderTheFixedName()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var contracts = Path.Combine(root, "Acme.Contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
                PackageIcon = Option<string>.Some("assets/logo.png"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            foreach (var project in new[] { sdk, contracts })
            {
                var text = File.ReadAllText(
                    Path.Combine(project, Path.GetFileName(project) + ".csproj"));
                Assert.Contains("<PackageIcon>icon-128.png</PackageIcon>", text);
                Assert.Contains(
                    "<None Include=\"assets/logo.png\" Pack=\"true\" PackagePath=\"icon-128.png\" />",
                    text);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A tag the author already listed is not repeated when the project's own tags are joined, so a
    /// package carries each tag once however the answers spell it.
    /// </summary>
    [Fact]
    public void Generate_JoinsProjectTagsWithoutRepeatingTheAuthorsOwn()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var contracts = Path.Combine(root, "Acme.Contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
                PackageTags = Option<string>.Some("acme;REST;contracts"),
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var sdkProject = File.ReadAllText(Path.Combine(sdk, "Acme.Sdk.csproj"));
            Assert.Contains("<PackageTags>acme;REST;contracts;api;httpclient</PackageTags>", sdkProject);

            var contractsProject = File.ReadAllText(Path.Combine(contracts, "Acme.Contracts.csproj"));
            Assert.Contains("<PackageTags>acme;REST;contracts;models</PackageTags>", contractsProject);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Every generated file declares one top-level type, so a change that packs a second type into
    /// an existing file fails here rather than after a reader opens the file. A generic and its
    /// non-generic counterpart are one type family and share a file.
    /// </summary>
    [Fact]
    public void Generate_DeclaresOneTopLevelTypePerFile()
    {
        var root = Scratch();
        try
        {
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = Path.Combine(root, "Acme.Sdk"),
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
            Assert.NotEmpty(files);

            // The rule the loop below applies: two unrelated declarations are two types, while a
            // generic and its non-generic counterpart are one family.
            Assert.Equal(2, DeclaredTypes("public class A\r\n{\r\n}\r\n\r\npublic class B\r\n{\r\n}").Count);
            Assert.Single(DeclaredTypes(
                "public class A\r\n{\r\n}\r\n\r\npublic sealed class A<T> : A\r\n{\r\n}"));

            foreach (var file in files)
            {
                Assert.True(
                    DeclaredTypes(File.ReadAllText(file)).Count <= 1,
                    $"{Path.GetRelativePath(root, file)} declares more than one top-level type.");
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The names of the types declared at column zero, with generic arity dropped, so nested types do
    /// not count and <c>ApiResponse</c> beside <c>ApiResponse&lt;T&gt;</c> is one family.
    /// </summary>
    private static HashSet<string> DeclaredTypes(string text) =>
        text.Split('\n')
            .Select(static line => DeclaredType(line.TrimEnd('\r')))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

    private static string? DeclaredType(string line)
    {
        if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line[0] == '#' ||
            line.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        var tokens = line.Split(' ', '(', ':', '{', '<', ',', '[', ';');
        for (var index = 0; index < tokens.Length - 1; index++)
        {
            if (tokens[index] is "class" or "interface" or "struct" or "record" or "enum")
            {
                return tokens[index + 1];
            }
        }

        return null;
    }

    /// <summary>
    /// A long parameter default is hoisted into one shared class, and that class is written to a
    /// file of its own rather than beneath a slice's declarations.
    /// </summary>
    [Fact]
    public void Generate_PutsTheHoistedParameterDefaultsInTheirOwnFile()
    {
        var root = Scratch();
        try
        {
            var specPath = Path.Combine(root, "openapi.json");
            File.WriteAllText(specPath, DefaultsSpec);
            var sdk = Path.Combine(root, "Acme.Sdk");
            var contracts = Path.Combine(root, "Acme.Contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = false,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var declarations = File.ReadAllText(
                Path.Combine(sdk, "Features", "Shared", "ParameterDefaults.cs"));
            Assert.Contains("internal static class ParameterDefaults", declarations);
            Assert.Contains("internal const string DocumentsFields =", declarations);
            Assert.DoesNotContain("file static class", declarations);

            foreach (var slice in new[] { "DocumentsClient.cs", "DocumentsApi.cs" })
            {
                var text = File.ReadAllText(
                    Path.Combine(sdk, "Features", "Documents", slice));
                Assert.Contains("ParameterDefaults.DocumentsFields", text);
                Assert.DoesNotContain("class ParameterDefaults", text);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A scaffold file an earlier run wrote and this one no longer writes is deleted, because the
    /// manifest still records the bytes it wrote and nothing touched them since.
    /// </summary>
    [Fact]
    public void Generate_RemovesAStaleScaffoldFileAPreviousRunWrote()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var options = Scaffolding(root, sdk, Path.Combine(root, "Acme.Contracts"));

            var first = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, first.Status);
            var manifest = Assert.IsType<string>(first.OutputManifestFile);
            Assert.EndsWith("Acme.Sdk.apigen.manifest.json", manifest);
            Assert.Equal(11, Entries(manifest, "scaffold").Count);
            Assert.Contains(
                Entries(manifest, "generated"),
                entry => entry["path"]!.GetValue<string>().EndsWith("Document.cs", StringComparison.Ordinal));

            Record(manifest, "Acme.Sdk/RetiredRuntime.cs", "// retired\r\n");

            var second = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, second.Status);
            Assert.Equal(["Acme.Sdk/RetiredRuntime.cs"], second.RemovedScaffoldFiles);
            Assert.False(File.Exists(Path.Combine(sdk, "RetiredRuntime.cs")));
            Assert.Equal(11, Entries(manifest, "scaffold").Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A stale file the author edited is not the generator's any more: it stays, and the run says so.
    /// </summary>
    [Fact]
    public void Generate_KeepsAnEditedStaleScaffoldFile()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var options = Scaffolding(root, sdk, Path.Combine(root, "Acme.Contracts"));

            var first = CodeGenerator.Generate(options);
            var manifest = Assert.IsType<string>(first.OutputManifestFile);

            var retired = Path.Combine(sdk, "RetiredRuntime.cs");
            Record(manifest, "Acme.Sdk/RetiredRuntime.cs", "// retired\r\n");
            File.WriteAllText(retired, "// edited by hand\r\n");

            var second = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, second.Status);
            Assert.Empty(second.RemovedScaffoldFiles);
            Assert.Equal("// edited by hand\r\n", File.ReadAllText(retired));
            Assert.Contains(
                second.Warnings,
                warning => warning.Contains("stale scaffold file", StringComparison.Ordinal) &&
                           warning.Contains("was edited and is left alone", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The opt-out deletes nothing, but still rewrites the record and keeps the stale entry, so a
    /// later clean run can remove it.
    /// </summary>
    [Fact]
    public void NoClean_LeavesTheStaleScaffoldFileAndStillRecordsIt()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var options = Scaffolding(root, sdk, Path.Combine(root, "Acme.Contracts"));

            var first = CodeGenerator.Generate(options);
            var manifest = Assert.IsType<string>(first.OutputManifestFile);
            var retired = Path.Combine(sdk, "RetiredRuntime.cs");
            Record(manifest, "Acme.Sdk/RetiredRuntime.cs", "// retired\r\n");

            var second = CodeGenerator.Generate(options with { Clean = false });

            Assert.Equal(GenerationStatus.Succeeded, second.Status);
            Assert.NotNull(second.OutputManifestFile);
            Assert.Empty(second.RemovedScaffoldFiles);
            Assert.True(File.Exists(retired));
            Assert.Contains(
                Entries(manifest, "scaffold"),
                entry => entry["path"]!.GetValue<string>() == "Acme.Sdk/RetiredRuntime.cs");

            var third = CodeGenerator.Generate(options);

            Assert.Equal(["Acme.Sdk/RetiredRuntime.cs"], third.RemovedScaffoldFiles);
            Assert.False(File.Exists(retired));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The manifest records every file the emitted trees hold, not just the scaffold, so the record
    /// describes the whole output.
    /// </summary>
    [Fact]
    public void Generate_RecordsTheGeneratedTreesInTheManifest()
    {
        var root = Scratch();
        try
        {
            var options = Scaffolding(
                root,
                Path.Combine(root, "Acme.Sdk"),
                Path.Combine(root, "Acme.Contracts"));

            var result = CodeGenerator.Generate(options);

            var manifest = Assert.IsType<string>(result.OutputManifestFile);
            var generated = Entries(manifest, "generated")
                .Select(entry => entry["path"]!.GetValue<string>())
                .ToList();

            Assert.Contains("Acme.Contracts/Models/Document/Document.cs", generated);
            Assert.Contains(
                generated,
                path => path.StartsWith("Acme.Sdk/Features/", StringComparison.Ordinal) &&
                        path.EndsWith("Client.cs", StringComparison.Ordinal));
            Assert.DoesNotContain(generated, path => path.EndsWith(".apigen.manifest.json", StringComparison.Ordinal));

            var second = CodeGenerator.Generate(options);

            Assert.Equal(manifest, second.OutputManifestFile);
            Assert.Equal(
                File.ReadAllText(manifest),
                File.ReadAllText(Assert.IsType<string>(second.OutputManifestFile)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A json-schema tree a later run no longer asks for is stale generated output: it is pruned file
    /// by file while unchanged, and an edited schema is kept with a warning.
    /// </summary>
    [Fact]
    public void Generate_PrunesAJsonSchemaTreeTheRunNoLongerWrites()
    {
        var root = Scratch();
        try
        {
            var schemas = Path.Combine(root, "schemas");
            var options = Scaffolding(
                root,
                Path.Combine(root, "Acme.Sdk"),
                Path.Combine(root, "Acme.Contracts")) with
            {
                JsonSchemaDirectory = schemas,
            };

            var first = CodeGenerator.Generate(options);

            var manifest = Assert.IsType<string>(first.OutputManifestFile);
            var schemaFiles = Directory.GetFiles(schemas, "*.schema.json", SearchOption.AllDirectories);
            Assert.Equal(2, schemaFiles.Length);
            Assert.Contains(
                Entries(manifest, "generated"),
                entry => entry["path"]!.GetValue<string>().EndsWith(".schema.json", StringComparison.Ordinal));

            File.WriteAllText(schemaFiles[0], "{ \"edited\": true }");

            var second = CodeGenerator.Generate(options with { JsonSchemaDirectory = null });

            Assert.Single(second.RemovedGeneratedFiles);
            Assert.Single(Directory.GetFiles(schemas, "*.schema.json", SearchOption.AllDirectories));
            Assert.Contains(
                second.Warnings,
                warning => warning.Contains("stale generated file", StringComparison.Ordinal) &&
                           warning.Contains("was edited and is left alone", StringComparison.Ordinal));
            Assert.DoesNotContain(
                Entries(manifest, "generated"),
                entry => entry["path"]!.GetValue<string>().EndsWith(".schema.json", StringComparison.Ordinal));

            // The edited schema stays where it is; it was the author's the moment it changed.
            Assert.Equal(
                "{ \"edited\": true }",
                File.ReadAllText(Directory.GetFiles(schemas, "*.schema.json", SearchOption.AllDirectories).Single()));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A version 1 manifest kept one <c>files</c> array; it is read as the scaffold half.</summary>
    [Fact]
    public void Generate_ReadsAVersionOneManifestAsTheScaffoldHalf()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var options = Scaffolding(root, sdk, Path.Combine(root, "Acme.Contracts"));

            var first = CodeGenerator.Generate(options);
            var manifest = Assert.IsType<string>(first.OutputManifestFile);
            var retired = Path.Combine(sdk, "RetiredRuntime.cs");
            Record(manifest, "Acme.Sdk/RetiredRuntime.cs", "// retired\r\n");

            var current = JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
            var files = new JsonArray();
            foreach (var entry in current["scaffold"]!.AsArray())
            {
                files.Add(entry!.DeepClone());
            }

            File.WriteAllText(
                manifest,
                new JsonObject { ["version"] = 1, ["files"] = files }.ToJsonString());

            var second = CodeGenerator.Generate(options);

            Assert.Equal(["Acme.Sdk/RetiredRuntime.cs"], second.RemovedScaffoldFiles);
            Assert.False(File.Exists(retired));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The options every manifest test starts from: the pair, scaffolded and cleaned.</summary>
    private static GenerationOptions Scaffolding(string root, string sdk, string contracts) => new()
    {
        SpecPath = WriteSpec(root),
        SdkDirectory = sdk,
        ContractsDirectory = contracts,
        Namespace = "Acme.Sdk",
        ContractsNamespace = "Acme.Contracts",
        ClientClassName = "AcmeClient",
        ApiInterfaceName = "IAcmeApi",
        ServiceName = "Acme",
        FallbackBaseUrl = "https://acme.test/api/",
        Scaffold = true,
        Clean = true,
    };

    private static List<JsonObject> Entries(string manifest, string section) =>
        JsonNode.Parse(File.ReadAllText(manifest))![section]!.AsArray()
            .Select(node => node!.AsObject())
            .ToList();

    /// <summary>Leaves a file and the manifest entry an older generator would have written for it.</summary>
    private static void Record(string manifest, string relative, string text)
    {
        var file = Path.Combine(Path.GetDirectoryName(manifest)!, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);

        var document = JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
        document["scaffold"]!.AsArray().Add(new JsonObject
        {
            ["path"] = relative,
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))),
        });
        File.WriteAllText(manifest, document.ToJsonString());
    }

    private const string DefaultsSpec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/documents": {
              "get": {
                "parameters": [
                  {
                    "name": "fields",
                    "in": "query",
                    "schema": {
                      "type": "string",
                      "default": "$type,id,created,updated,summary,description,project,reporter"
                    }
                  },
                  { "name": "top", "in": "query", "schema": { "type": "integer", "default": 10 } }
                ],
                "responses": { "204": { "description": "done" } }
              }
            }
          },
          "components": { "schemas": {} }
        }
        """;

    private const string Spec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/documents": {
              "get": {
                "summary": "List documents",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "array",
                          "items": { "$ref": "#/components/schemas/Doc" }
                        }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Document": {
                "type": "object",
                "properties": { "id": { "type": "string" } }
              },
              "Doc": {
                "type": "object",
                "allOf": [ { "$ref": "#/components/schemas/Document" } ],
                "properties": { "name": { "type": "string" } }
              }
            }
          }
        }
        """;

    [Fact]
    public void Generate_WithResilience_ChainsTheHandlerAndReferencesThePackage()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var extension = Path.Combine(sdk, "AcmeServiceCollectionExtensions.cs");
            var options = new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
                Resilience = true,
            };

            Assert.Equal(GenerationStatus.Succeeded, CodeGenerator.Generate(options).Status);

            var code = File.ReadAllText(extension);
            Assert.Contains(".AddStandardResilienceHandler();", code, StringComparison.Ordinal);
            Assert.Contains("the standard resilience handler's defaults", code, StringComparison.Ordinal);
            Assert.Contains(
                "<PackageReference Include=\"Microsoft.Extensions.Http.Resilience\" Version=\"11.0.0\" />",
                File.ReadAllText(Path.Combine(sdk, "Acme.Sdk.csproj")),
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A <c>mutualTLS</c> scheme's credential is a certificate the transport presents, so it reaches
    /// the scaffolded registration as the primary handler's certificate slot instead of a property
    /// the client sends, and a run carrying the scheme warns about nothing.
    /// </summary>
    [Fact]
    public void Generate_WithMutualTls_PutsTheCertificateInThePrimaryHandler()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var spec = Path.Combine(root, "openapi.json");
            File.WriteAllText(spec, MutualTlsSpec);
            var options = new GenerationOptions
            {
                SpecPath = spec,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            };

            var result = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.DoesNotContain(
                result.Warnings,
                warning => warning.Contains("mutualTLS", StringComparison.Ordinal)
                    || warning.Contains("'mtls'", StringComparison.Ordinal));

            var registration = File.ReadAllText(Path.Combine(sdk, "AcmeServiceCollectionExtensions.cs"));
            Assert.Contains(
                "using System.Security.Cryptography.X509Certificates;", registration, StringComparison.Ordinal);
            Assert.Contains("X509Certificate2? clientCertificate = null", registration, StringComparison.Ordinal);
            Assert.Contains(
                "The document names a <c>mutualTLS</c> security scheme", registration, StringComparison.Ordinal);
            Assert.Contains("IHttpClientBuilder builder = services", registration, StringComparison.Ordinal);
            Assert.Contains("builder.ConfigurePrimaryHttpMessageHandler(", registration, StringComparison.Ordinal);
            Assert.Contains(
                "() => new HttpClientHandler { ClientCertificates = { clientCertificate } });",
                registration,
                StringComparison.Ordinal);
            Assert.Contains("return builder;", registration, StringComparison.Ordinal);
            Assert.DoesNotContain("public string?", registration, StringComparison.Ordinal);

            // The certificate is not a value a request carries, so the client declares no credential
            // and the operation it secures is an ordinary send.
            Assert.False(
                File.Exists(Path.Combine(sdk, "Features", "Shared", "AcmeClientSecurity.cs")));
            var secure = File.ReadAllText(
                Directory.GetFiles(
                    Path.Combine(sdk, "Features"), "SecureClient.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public async Task<ApiResponse> GetSecureAsync(", secure, StringComparison.Ordinal);
            Assert.DoesNotContain("TryAddWithoutValidation", secure, StringComparison.Ordinal);
            Assert.DoesNotContain("cookies", secure, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// An OAuth 2.0 scheme's own details reach the generated tree: a file of constants states the
    /// flow's authorization and token URLs and the scopes it grants, the scaffolded registration
    /// points a caller at it, and the request still carries the same bearer header a token would.
    /// </summary>
    [Fact]
    public void Generate_WritesTheDetailsEachSecuritySchemeStates()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var spec = Path.Combine(root, "openapi.json");
            File.WriteAllText(spec, OAuthSpec);
            var options = new GenerationOptions
            {
                SpecPath = spec,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            };

            var result = CodeGenerator.Generate(options);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.DoesNotContain(
                result.Warnings,
                warning => warning.Contains("'oauth'", StringComparison.Ordinal));

            var schemes = File.ReadAllText(Path.Combine(sdk, "AcmeSecuritySchemes.cs"));
            Assert.Contains("namespace Acme.Sdk;", schemes, StringComparison.Ordinal);
            Assert.Contains("public static class AcmeSecuritySchemes", schemes, StringComparison.Ordinal);
            Assert.Contains(
                "The <c>authorizationCode</c> flow's <c>authorizationUrl</c>.",
                schemes,
                StringComparison.Ordinal);
            Assert.Contains(
                "public const string AuthorizationCodeAuthorizationUrl = "
                    + "\"https://auth.example.test/authorize\";",
                schemes,
                StringComparison.Ordinal);
            Assert.Contains(
                "public const string AuthorizationCodeTokenUrl = "
                    + "\"https://auth.example.test/token\";",
                schemes,
                StringComparison.Ordinal);
            Assert.Contains(
                "public const string AuthorizationCodeScopeReadDocuments = \"read:documents\";",
                schemes,
                StringComparison.Ordinal);
            Assert.Contains(
                "public const string DeviceAuthorizationUrl = \"https://auth.example.test/device\";",
                schemes,
                StringComparison.Ordinal);

            var registration = File.ReadAllText(Path.Combine(sdk, "AcmeServiceCollectionExtensions.cs"));
            Assert.Contains(
                "are in <see cref=\"AcmeSecuritySchemes\"/>.",
                registration,
                StringComparison.Ordinal);

            // The flow says how a caller obtains a token; the request under it is unchanged.
            var secured = File.ReadAllText(
                Directory.GetFiles(
                    Path.Combine(sdk, "Features"), "DocumentsClient.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public async Task<ApiResponse> GetDocumentsAsync(", secured, StringComparison.Ordinal);
            Assert.DoesNotContain("https://auth.example.test", secured, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The emitted C# reads like hand-written C# of its own language version: a collection
    /// expression wherever a list starts empty and a target-typed <c>new</c> wherever the declared
    /// type already names the type.
    /// </summary>
    [Fact]
    public void Generate_EmitsModernCollectionSyntax()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "openapi.json");
            File.WriteAllText(
                spec,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Acme", "version": "2026.3" },
                  "servers": [ { "url": "https://acme.test/api/" } ],
                  "paths": {
                    "/documents": {
                      "get": {
                        "parameters": [
                          { "name": "q", "in": "query", "schema": { "type": "string" } }
                        ],
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": {
                                  "type": "array",
                                  "items": { "$ref": "#/components/schemas/Doc" }
                                }
                              }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": { "Doc": { "type": "object", "properties": { "name": { "type": "string" } } } }
                  }
                }
                """);

            var sdk = Path.Combine(root, "Acme.Sdk");
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = spec,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var client = File.ReadAllText(
                Path.Combine(sdk, "Features", "Documents", "DocumentsClient.cs"));
            Assert.Contains("List<KeyValuePair<string, string?>> queryParameters = [];", client);
            Assert.DoesNotContain("new List<", client);

            var runtime = File.ReadAllText(Path.Combine(sdk, "AcmeClient.cs"));
            Assert.Contains("IReadOnlyList<T> items = [];", runtime);
            Assert.Contains("Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);", runtime);
            Assert.DoesNotContain("Array.Empty", runtime);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The client wraps a <see cref="HttpClient"/> it does not own: its one constructor takes that
    /// client, and the registration reaches it only through a typed <c>AddHttpClient</c>, so
    /// <c>IHttpClientFactory</c> owns the pool and the handler chain. A search for a constructor
    /// call cannot prove this — the signature is what has to hold — so the emitted constructor is
    /// read back and compared whole.
    /// </summary>
    [Fact]
    public void Generate_InjectsTheCallerOwnedHttpClient()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var client = File.ReadAllText(Path.Combine(sdk, "AcmeClient.cs"));
            var constructors = client
                .Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.StartsWith("public AcmeClient(", StringComparison.Ordinal))
                .ToArray();

            string[] expected = ["public AcmeClient(HttpClient httpClient)"];
            Assert.Equal(expected, constructors);
            Assert.Contains("ArgumentNullException.ThrowIfNull(httpClient);", client);
            Assert.DoesNotContain("new HttpClient(", client, StringComparison.Ordinal);

            var registration = File.ReadAllText(
                Path.Combine(sdk, "AcmeServiceCollectionExtensions.cs"));
            Assert.Contains(
                ".AddHttpClient<IAcmeApi, AcmeClient>(client => client.BaseAddress = baseAddress)",
                registration,
                StringComparison.Ordinal);
            Assert.DoesNotContain("new AcmeClient(", registration, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The client resolves its serializer metadata from the generated context, so a model the
    /// context omits is a type the client cannot read: it throws at run time, where reflection
    /// would have answered. The models and the context are emitted from different places, so the
    /// two sets are compared rather than assumed equal — every model the tree declares must be
    /// registered, as itself and as a list, and no name may be registered without a model.
    /// </summary>
    [Fact]
    public void Generate_RegistersEveryModelInTheJsonContext()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "openapi.json");
            File.WriteAllText(
                spec,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Acme", "version": "2026.3" },
                  "servers": [ { "url": "https://acme.test/api/" } ],
                  "paths": {
                    "/documents": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": {
                                  "type": "array",
                                  "items": { "$ref": "#/components/schemas/Doc" }
                                }
                              }
                            }
                          }
                        }
                      },
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/json": {
                              "schema": { "$ref": "#/components/schemas/Doc" }
                            }
                          }
                        },
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": { "$ref": "#/components/schemas/Doc" }
                              }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Doc": {
                        "type": "object",
                        "properties": {
                          "id": { "type": "string" },
                          "tags": {
                            "type": "array",
                            "items": { "$ref": "#/components/schemas/Tag" }
                          }
                        }
                      },
                      "Tag": {
                        "type": "object",
                        "properties": { "name": { "type": "string" } }
                      },
                      "Owner": {
                        "type": "object",
                        "properties": { "login": { "type": "string" } }
                      }
                    }
                  }
                }
                """);

            var sdk = Path.Combine(root, "Acme.Sdk");
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = spec,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var declared = Directory
                .EnumerateFiles(
                    Path.Combine(root, "Acme.Contracts", "Models"),
                    "*.cs",
                    SearchOption.AllDirectories)
                .SelectMany(static file => Regex
                    .Matches(
                        File.ReadAllText(file),
                        @"^public partial record (\w+)",
                        RegexOptions.Multiline)
                    .Select(static match => match.Groups[1].Value))
                .OrderBy(static name => name, StringComparer.Ordinal)
                .ToArray();

            var context = File.ReadAllText(
                Path.Combine(sdk, "Features", "Shared", "AcmeJsonContext.cs"));
            var registered = Regex
                .Matches(context, @"\[JsonSerializable\(typeof\(Contracts\.(\w+)\)\)\]")
                .Select(static match => match.Groups[1].Value)
                .OrderBy(static name => name, StringComparer.Ordinal)
                .ToArray();

            Assert.NotEmpty(declared);
            Assert.Equal(declared, registered);

            foreach (var name in declared)
            {
                Assert.Contains(
                    $"[JsonSerializable(typeof(List<Contracts.{name}>))]",
                    context,
                    StringComparison.Ordinal);
            }

            var settings = File.ReadAllText(Path.Combine(sdk, "AcmeJson.cs"));
            Assert.Contains(
                "TypeInfoResolver = AcmeJsonContext.Default,",
                settings,
                StringComparison.Ordinal);
            Assert.DoesNotContain("DefaultJsonTypeInfoResolver", settings, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A model is an immutable record, and the four ways a property can be declared decide its
    /// shape: a required writable one is <c>required</c>, an optional one is nullable, a required
    /// but read-only one is neither (a caller cannot know a value the server always writes) and so
    /// keeps an initializer, and a required nullable one reads as optional. Nothing is settable.
    /// </summary>
    [Fact]
    public void Generate_EmitsRequiredAndOptionalModelProperties()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "openapi.json");
            File.WriteAllText(
                spec,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Acme", "version": "2026.3" },
                  "servers": [ { "url": "https://acme.test/api/" } ],
                  "paths": {
                    "/edges": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": { "$ref": "#/components/schemas/Edge" }
                              }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Edge": {
                        "type": "object",
                        "required": [ "id", "name", "count", "label" ],
                        "properties": {
                          "id": { "type": "string", "readOnly": true },
                          "name": { "type": "string" },
                          "count": { "type": "integer", "format": "int32" },
                          "label": { "type": "string", "nullable": true },
                          "note": { "type": "string" },
                          "tags": {
                            "type": "array",
                            "items": { "type": "string" }
                          }
                        }
                      }
                    }
                  }
                }
                """);

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = spec,
                SdkDirectory = Path.Combine(root, "Acme.Sdk"),
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var model = File.ReadAllText(
                Directory
                    .EnumerateFiles(
                        Path.Combine(root, "Acme.Contracts", "Models"),
                        "*.cs",
                        SearchOption.AllDirectories)
                    .Single());

            Assert.Contains("public partial record Edge", model);
            Assert.DoesNotContain("{ get; set; }", model);

            // Required and writable: the caller must supply it, so no initializer is needed.
            Assert.Contains("public required string Name { get; init; }", model);
            Assert.Contains("public required int Count { get; init; }", model);

            // Required but read-only: the server writes it and a caller never does.
            Assert.Contains("public string Id { get; init; } = default!;", model);

            // Required and nullable, and merely optional: both read as optional.
            Assert.Contains("public string? Label { get; init; }", model);
            Assert.Contains("public string? Note { get; init; }", model);
            Assert.Contains("public List<string>? Tags { get; init; }", model);

            Assert.Equal(
                Regex.Matches(model, @"\[JsonPropertyName\(").Count,
                Regex.Matches(model, @"\{ get; init; \}").Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Every endpoint is one asynchronous, cancellable call: the client method is
    /// <c>public async Task&lt;…&gt;</c>, its name ends with <c>Async</c>, and the last parameter is a
    /// <see cref="CancellationToken"/> defaulting to <c>default</c>. The interface declares the same
    /// call without <c>async</c>. Nothing else in the suite reads a whole signature — the other
    /// tests name one member — so an emitter change that moved the token or dropped the suffix would
    /// reach a caller before a test noticed.
    /// </summary>
    [Fact]
    public void Generate_ShapesEveryEndpointAsAnAsyncCancellableCall()
    {
        var root = Scratch();
        try
        {
            var spec = Path.Combine(root, "openapi.json");
            File.WriteAllText(
                spec,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Acme", "version": "2026.3" },
                  "servers": [ { "url": "https://acme.test/api/" } ],
                  "paths": {
                    "/documents": {
                      "get": {
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": {
                                  "type": "array",
                                  "items": { "$ref": "#/components/schemas/Doc" }
                                }
                              }
                            }
                          }
                        }
                      },
                      "post": {
                        "requestBody": {
                          "required": true,
                          "content": {
                            "application/json": {
                              "schema": { "$ref": "#/components/schemas/Doc" }
                            }
                          }
                        },
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": { "$ref": "#/components/schemas/Doc" }
                              }
                            }
                          }
                        }
                      }
                    },
                    "/documents/{id}": {
                      "get": {
                        "parameters": [
                          { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                        ],
                        "responses": {
                          "200": {
                            "description": "ok",
                            "content": {
                              "application/json": {
                                "schema": { "$ref": "#/components/schemas/Doc" }
                              }
                            }
                          }
                        }
                      }
                    }
                  },
                  "components": {
                    "schemas": {
                      "Doc": { "type": "object", "properties": { "name": { "type": "string" } } }
                    }
                  }
                }
                """);

            var sdk = Path.Combine(root, "Acme.Sdk");
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = spec,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            var features = Path.Combine(sdk, "Features");
            var endpoints = Directory
                .GetFiles(features, "*Client.cs", SearchOption.AllDirectories)
                .SelectMany(path => Signatures(
                    File.ReadAllText(path),
                    @"^    public async (Task(?:<[^()]*>)?) (\w+)\($"))
                .ToArray();

            var declarations = Directory
                .GetFiles(features, "*Api.cs", SearchOption.AllDirectories)
                .SelectMany(path => Signatures(
                    File.ReadAllText(path),
                    @"^    (Task(?:<[^()]*>)?) (\w+)\($"))
                .ToArray();

            // Three operations, so a sweep that found nothing cannot pass as a clean tree.
            Assert.Equal(3, endpoints.Length);
            Assert.Equal(3, declarations.Length);
            Assert.Equal(3, endpoints.Select(static endpoint => endpoint.Name).Distinct().Count());

            foreach (var (name, returnType, lastParameter) in endpoints.Concat(declarations))
            {
                Assert.True(
                    name.EndsWith("Async", StringComparison.Ordinal),
                    $"{name} does not end with Async.");
                Assert.True(
                    returnType == "Task" ||
                        (returnType.StartsWith("Task<", StringComparison.Ordinal) &&
                            returnType.EndsWith('>')),
                    $"{name} returns {returnType} instead of Task or Task<T>.");
                Assert.Equal("CancellationToken cancellationToken = default", lastParameter);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The return type, name and last parameter line of each method whose header matches
    /// <paramref name="pattern"/>, read from the text rather than matched one method at a time: the
    /// parameter block runs from the header's opening parenthesis to the line that closes it.
    /// </summary>
    private static (string Name, string ReturnType, string LastParameter)[] Signatures(
        string text,
        string pattern)
    {
        // Every emitted file is CRLF, so the anchor has to sit before the carriage return.
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        return
        [
            .. new Regex(pattern, RegexOptions.Multiline)
                .Matches(lines)
                .Select(match =>
                {
                    var tail = lines[(match.Index + match.Length)..];
                    var close = tail.IndexOf("\n    )", StringComparison.Ordinal);
                    Assert.True(close > 0, $"{match.Groups[2].Value} has no closing parenthesis line.");

                    string[] parameters = [.. tail[..close]
                        .Split('\n')
                        .Select(static line => line.Trim())
                        .Where(static line => line.Length > 0)];

                    Assert.NotEmpty(parameters);
                    return (match.Groups[2].Value, match.Groups[1].Value, parameters[^1]);
                }),
        ];
    }

    private const string MutualTlsSpec =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "security": [ { "mtls": [] } ],
          "paths": {
            "/secure": {
              "get": {
                "responses": { "200": { "description": "ok" } }
              }
            }
          },
          "components": {
            "securitySchemes": {
              "mtls": { "type": "mutualTLS" }
            }
          }
        }
        """;

    private const string OAuthSpec =
        """
        {
          "openapi": "3.2.1",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "security": [ { "oauth": ["read:documents"] } ],
          "paths": {
            "/documents": {
              "get": {
                "responses": { "200": { "description": "ok" } }
              }
            }
          },
          "components": {
            "securitySchemes": {
              "oauth": {
                "type": "oauth2",
                "flows": {
                  "authorizationCode": {
                    "authorizationUrl": "https://auth.example.test/authorize",
                    "tokenUrl": "https://auth.example.test/token",
                    "refreshUrl": "https://auth.example.test/refresh",
                    "scopes": { "read:documents": "Read the documents." }
                  },
                  "deviceAuthorization": {
                    "deviceAuthorizationUrl": "https://auth.example.test/device",
                    "tokenUrl": "https://auth.example.test/token",
                    "scopes": { "read:documents": "Read the documents." }
                  }
                }
              }
            }
          }
        }
        """;

    /// <summary>
    /// A webhook is delivered by the server rather than called by the client, so the scaffold
    /// registers the receiver a host implements for it: one type parameter per declared webhook,
    /// constrained to that webhook's interface, and no such call when the document declares none.
    /// </summary>
    [Fact]
    public void Generate_RegistersAReceiverForEachDeclaredWebhook()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var spec = Path.Combine(root, "webhooks.json");
            File.WriteAllText(spec, WebhookSpec);
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = spec,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);

            // The receivers live in the contracts project, so the client names that namespace once.
            var registration = File.ReadAllText(Path.Combine(sdk, "AcmeReceiverRegistrations.cs"));
            Assert.Contains("using Acme.Contracts;", registration, StringComparison.Ordinal);
            Assert.Contains(
                "public static class AcmeReceiverRegistrations",
                registration,
                StringComparison.Ordinal);
            Assert.Contains(
                "public static IServiceCollection AddAcmeReceivers<",
                registration,
                StringComparison.Ordinal);
            Assert.Contains(
                "where TNewIssue : class, INewIssueReceiver",
                registration,
                StringComparison.Ordinal);
            Assert.Contains(
                "services.AddTransient<INewIssueReceiver, TNewIssue>();",
                registration,
                StringComparison.Ordinal);
            Assert.Contains(
                "The receiver of the <c>newIssue</c> webhook.",
                registration,
                StringComparison.Ordinal);
            Assert.Contains(
                "where TIssueDeleted : class, IIssueDeletedReceiver",
                registration,
                StringComparison.Ordinal);
            Assert.Contains(
                "services.AddTransient<IIssueDeletedReceiver, TIssueDeleted>();",
                registration,
                StringComparison.Ordinal);
            Assert.Contains(
                "ArgumentNullException.ThrowIfNull(services);",
                registration,
                StringComparison.Ordinal);
            Assert.Contains("return services;", registration, StringComparison.Ordinal);

            // The interfaces the registration names are the ones the webhooks wrote.
            Assert.Contains(
                result.Files,
                file => file.Path.EndsWith(
                    Path.Combine("Models", "Requests", "INewIssueReceiver.cs"),
                    StringComparison.Ordinal));
            Assert.Contains(
                result.Files,
                file => file.Path.EndsWith(
                    Path.Combine("Models", "Requests", "IIssueDeletedReceiver.cs"),
                    StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A document that declares no webhook writes no receiver registration at all.</summary>
    [Fact]
    public void Generate_WithoutWebhooks_WritesNoReceiverRegistration()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "Acme.Sdk");
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "Acme.Contracts"),
                Namespace = "Acme.Sdk",
                ContractsNamespace = "Acme.Contracts",
                ClientClassName = "AcmeClient",
                ApiInterfaceName = "IAcmeApi",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.False(File.Exists(Path.Combine(sdk, "AcmeReceiverRegistrations.cs")));
            Assert.DoesNotContain(
                result.ScaffoldedFiles,
                path => path.EndsWith("ReceiverRegistrations.cs", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private const string WebhookSpec =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Acme", "version": "2026.3" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {},
          "webhooks": {
            "newIssue": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "object",
                        "required": ["id"],
                        "properties": { "id": { "type": "string" } }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "ok" } }
              }
            },
            "issueDeleted": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "object",
                        "required": ["id"],
                        "properties": { "id": { "type": "string" } }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "ok" } }
              }
            }
          },
          "components": { "schemas": {} }
        }
        """;

    private static string WriteSpec(string directory)
    {
        var path = Path.Combine(directory, "openapi.json");
        File.WriteAllText(path, Spec);
        return path;
    }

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