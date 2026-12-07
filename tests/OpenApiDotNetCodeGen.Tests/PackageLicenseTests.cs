namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the licence a scaffold writes: the document's own SPDX expression fills
/// <c>PackageLicenseExpression</c> when the author gave no flag, the flag wins when it is given, and a
/// human name or a bare <c>url</c> writes no expression.
/// </summary>
public sealed class PackageLicenseTests
{
    [Fact]
    public void Generate_ReadsAnSpdxExpressionFromA31Identifier()
    {
        var root = Scratch();
        try
        {
            // A 3.1 document states the licence in identifier, which wins over its human name, and an
            // expression is written as the document wrote it.
            var projects = Generate(
                root,
                "3.1.0",
                """{ "name": "MIT License", "identifier": "MIT OR Apache-2.0" }""");

            Assert.Contains(
                "<PackageLicenseExpression>MIT OR Apache-2.0</PackageLicenseExpression>",
                projects.Sdk);
            Assert.Contains(
                "<PackageLicenseExpression>MIT OR Apache-2.0</PackageLicenseExpression>",
                projects.Contracts);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReadsAnSpdxNameFromA30Document()
    {
        var root = Scratch();
        try
        {
            // A 3.0 document has no identifier, so a name that is an expression fills the property.
            var projects = Generate(root, "3.0.3", """{ "name": "Apache-2.0" }""");

            Assert.Contains(
                "<PackageLicenseExpression>Apache-2.0</PackageLicenseExpression>",
                projects.Sdk);
            Assert.Contains(
                "<PackageLicenseExpression>Apache-2.0</PackageLicenseExpression>",
                projects.Contracts);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_IgnoresALicenceThatNamesNoExpression()
    {
        var root = Scratch();
        try
        {
            // A human name and a url are not an SPDX expression, so the placeholder stands and the
            // link is never written as a licence.
            var projects = Generate(
                root,
                "3.1.0",
                """{ "name": "Acme Commercial License", "url": "https://acme.test/licence.html" }""");

            Assert.Contains(
                "<PackageLicenseExpression>TODO: license</PackageLicenseExpression>",
                projects.Sdk);
            Assert.DoesNotContain("licence.html", projects.Sdk, StringComparison.Ordinal);
            Assert.DoesNotContain("Acme Commercial License", projects.Sdk, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_KeepsTheFlagOverTheDocument()
    {
        var root = Scratch();
        try
        {
            var projects = Generate(
                root,
                "3.1.0",
                """{ "name": "MIT", "identifier": "MIT" }""",
                "GPL-3.0-only");

            Assert.Contains(
                "<PackageLicenseExpression>GPL-3.0-only</PackageLicenseExpression>",
                projects.Sdk);
            Assert.DoesNotContain("<PackageLicenseExpression>MIT</PackageLicenseExpression>", projects.Sdk);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_LeavesThePropertyOutWhenTheFlagIsEmpty()
    {
        var root = Scratch();
        try
        {
            // An explicit empty flag says "no licence", which the document does not override.
            var projects = Generate(
                root,
                "3.1.0",
                """{ "name": "MIT", "identifier": "MIT" }""",
                string.Empty);

            Assert.DoesNotContain("<PackageLicenseExpression>", projects.Sdk, StringComparison.Ordinal);
            Assert.DoesNotContain("<PackageLicenseExpression>", projects.Contracts, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Generates the document and answers both project files.</summary>
    private static (string Sdk, string Contracts) Generate(
        string root,
        string version,
        string license,
        string? packageLicense = null)
    {
        var spec = Path.Combine(root, "openapi.json");
        File.WriteAllText(spec, Document(version, license));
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
            PackageLicense = Option<string>.From(packageLicense),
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

    /// <summary>A one-operation document whose licence block the test varies.</summary>
    private static string Document(string version, string license) =>
        $$"""
        {
          "openapi": "{{version}}",
          "info": {
            "title": "Acme",
            "version": "2026.3",
            "license": {{license}}
          },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {
            "/things": {
              "get": {
                "operationId": "listThings",
                "responses": { "204": { "description": "done" } }
              }
            }
          },
          "components": { "schemas": {} }
        }
        """;
}