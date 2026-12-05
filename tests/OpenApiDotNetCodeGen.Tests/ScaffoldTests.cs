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
                DiscriminatorAttributeName = "AcmeDiscriminator",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
                PackageVersion = "2.3.4",
                PackageAuthor = "AcmeTeam",
                PackageCopyrightHolder = "Acme Team",
                PackageUrl = "https://example.test/acme",
                PackageTags = "acme;client",
                PackageLicense = "Apache-2.0",
                PackageDescription = "Typed client for the Acme API.",
                PackageContractsDescription = "Models for the Acme client.",
                PackageReadme = string.Empty,
                PackageIcon = string.Empty,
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
            Assert.Contains(
                $"Copyright (c) {DateTime.UtcNow.Year} Acme Team",
                sdkProject);
            Assert.DoesNotContain("<PackageReadmeFile>", sdkProject);
            Assert.DoesNotContain("<PackageIcon>", sdkProject);
            Assert.DoesNotContain("<None Include", sdkProject);

            var contractsProject = File.ReadAllText(Path.Combine(contracts, "Acme.Contracts.csproj"));
            Assert.Contains(
                "<Description>Models for the Acme client.</Description>",
                contractsProject);
            Assert.Contains("<PackageId>Acme.Contracts</PackageId>", contractsProject);
            Assert.Contains("<PackageTags>acme;client;contracts;models</PackageTags>", contractsProject);
            Assert.DoesNotContain("<ProjectReference", contractsProject);
            Assert.DoesNotContain("Microsoft.Extensions.Http", contractsProject);

            var client = File.ReadAllText(Path.Combine(sdk, "AcmeClient.cs"));
            Assert.Contains("namespace Acme.Sdk;", client);
            Assert.Contains("public sealed partial class AcmeClient : IAcmeApi, IDisposable", client);
            Assert.Contains("DefaultBaseUrl = new(\"https://acme.test/api/\");", client);
            Assert.DoesNotContain("YouTrack", client, StringComparison.Ordinal);

            Assert.True(File.Exists(Path.Combine(sdk, "ApiResponse.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "AcmeApiException.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "AcmeDiscriminator.cs")));
            Assert.True(File.Exists(Path.Combine(sdk, "AcmeServiceCollectionExtensions.cs")));
            Assert.True(File.Exists(Path.Combine(contracts, "AcmeDiscriminatorAttribute.cs")));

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
                DiscriminatorAttributeName = "AcmeDiscriminator",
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
            EndsEveryLineWithCrlf(File.ReadAllText(Path.Combine(sdk, "ApiResponse.cs")));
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
                $"Copyright (c) {DateTime.UtcNow.Year} TODO: copyright holder",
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
                DiscriminatorAttributeName = "AcmeDiscriminator",
                ServiceName = "Acme",
                FallbackBaseUrl = "https://acme.test/api/",
                Scaffold = true,
                PackageIcon = "assets/logo.png",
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