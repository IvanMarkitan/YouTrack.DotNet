using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the publisher a scaffold writes: the document's <c>info.contact</c> fills the author and the
/// project URL when the flags are absent, the flags win when they are given, and a blank value is
/// ignored the way a missing one is.
/// </summary>
public sealed class SpecContactTests
{
    [Fact]
    public void Generate_ReadsTheAuthorAndTheUrlFromTheDocument()
    {
        var root = Scratch();
        try
        {
            var projects = Generate(
                root,
                """{ "name": "Acme Team", "url": "https://acme.test/support" }""");

            Assert.Contains("<Authors>Acme Team</Authors>", projects.Sdk);
            Assert.Contains("<PackageProjectUrl>https://acme.test/support</PackageProjectUrl>", projects.Sdk);
            Assert.Contains("<Authors>Acme Team</Authors>", projects.Contracts);
            Assert.Contains(
                "<PackageProjectUrl>https://acme.test/support</PackageProjectUrl>",
                projects.Contracts);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_KeepsTheFlagsOverTheDocument()
    {
        var root = Scratch();
        try
        {
            var projects = Generate(
                root,
                """{ "name": "Acme Team", "url": "https://acme.test/support" }""",
                packageAuthor: "Flag Team",
                packageUrl: "https://flag.test");

            Assert.Contains("<Authors>Flag Team</Authors>", projects.Sdk);
            Assert.Contains("<PackageProjectUrl>https://flag.test</PackageProjectUrl>", projects.Sdk);
            Assert.DoesNotContain("Acme Team", projects.Sdk, StringComparison.Ordinal);
            Assert.DoesNotContain("acme.test/support", projects.Sdk, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_LeavesTheUrlOutWhenTheFlagIsEmpty()
    {
        var root = Scratch();
        try
        {
            var projects = Generate(
                root,
                """{ "name": "Acme Team", "url": "https://acme.test/support" }""",
                packageUrl: string.Empty);

            Assert.DoesNotContain("<PackageProjectUrl>", projects.Sdk, StringComparison.Ordinal);
            Assert.DoesNotContain("acme.test/support", projects.Sdk, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesThePlaceholdersWhenTheDocumentNamesNoContact()
    {
        var root = Scratch();
        try
        {
            var projects = Generate(root, documentContact: null);

            Assert.Contains("<Authors>TODO: author</Authors>", projects.Sdk);
            Assert.Contains("<PackageProjectUrl>TODO: project URL</PackageProjectUrl>", projects.Sdk);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_IgnoresABlankContactValue()
    {
        var root = Scratch();
        try
        {
            var projects = Generate(root, """{ "name": "   ", "url": "" }""");

            Assert.Contains("<Authors>TODO: author</Authors>", projects.Sdk);
            Assert.Contains("<PackageProjectUrl>TODO: project URL</PackageProjectUrl>", projects.Sdk);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Generates the document and answers both project files.</summary>
    private static (string Sdk, string Contracts) Generate(
        string root,
        string? documentContact,
        string? packageAuthor = null,
        string? packageUrl = null)
    {
        var spec = Path.Combine(root, "openapi.json");
        File.WriteAllText(spec, Document(documentContact));
        var sdk = Path.Combine(root, "Acme.Sdk");
        var contracts = Path.Combine(root, "Acme.Contracts");
        var result = CodeGenerator.Generate(new GenerationOptions
        {
            SpecPath = spec,
            SdkDirectory = sdk,
            ContractsDirectory = contracts,
            Namespace = "Acme.Sdk",
            ContractsNamespace = "Acme.Contracts",
            ClientClassName = "AcmeClient",
            ApiInterfaceName = "IAcmeApi",
            ServiceName = "Acme",
            FallbackBaseUrl = "https://acme.test/api/",
            Scaffold = true,
            PackageAuthor = packageAuthor ?? GenerationOptions.DefaultPackageAuthor,
            PackageUrl = Option<string>.From(packageUrl),
        });

        Assert.Equal(GenerationStatus.Succeeded, result.Status);
        return (File.ReadAllText(Path.Combine(sdk, "Acme.Sdk.csproj")),
            File.ReadAllText(Path.Combine(contracts, "Acme.Contracts.csproj")));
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

    /// <summary>A one-operation document whose contact block the test varies.</summary>
    private static string Document(string? contact)
    {
        var info = new JsonObject { ["title"] = "Acme", ["version"] = "2026.3" };
        if (contact is not null)
        {
            info["contact"] = JsonNode.Parse(contact);
        }

        return new JsonObject
        {
            ["openapi"] = "3.1.0",
            ["info"] = info,
            ["servers"] = new JsonArray { new JsonObject { ["url"] = "https://acme.test/api/" } },
            ["paths"] = new JsonObject
            {
                ["/things"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["operationId"] = "listThings",
                        ["responses"] = new JsonObject
                        {
                            ["204"] = new JsonObject { ["description"] = "done" },
                        },
                    },
                },
            },
            ["components"] = new JsonObject { ["schemas"] = new JsonObject() },
        }.ToJsonString();
    }
}