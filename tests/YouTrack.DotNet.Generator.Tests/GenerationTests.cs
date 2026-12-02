namespace YouTrack.DotNet.Generator.Tests;

/// <summary>Guards the public facade: results and counts, not console output.</summary>
public sealed class GenerationTests
{
    [Fact]
    public void Generate_WritesTheTreeAndReportsCounts()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(root, ValidSpec);
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(1, result.ModelCount);
            Assert.Equal(1, result.OperationCount);
            Assert.Equal("https://example.test/api/", result.BaseUrl);
            Assert.DoesNotContain(
                result.LintFindings,
                finding => finding.Severity == LintSeverity.Error);
            Assert.Contains(result.Warnings, warning => warning.Contains("no model domain for Document"));
            Assert.NotEmpty(Directory.GetFiles(
                Path.Combine(contracts, "Models"),
                "*.g.cs",
                SearchOption.AllDirectories));
            Assert.NotEmpty(Directory.GetFiles(
                Path.Combine(sdk, "Features"),
                "*.g.cs",
                SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RejectsASchemaViolationBeforeWriting()
    {
        var root = Scratch();
        try
        {
            var specPath = WriteSpec(
                root,
                """
                {
                  "openapi": "3.0.1",
                  "info": { "title": "Probe", "version": "1.0" },
                  "paths": {},
                  "webhooks": {}
                }
                """);
            var sdk = Path.Combine(root, "sdk");

            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = sdk,
                ContractsDirectory = Path.Combine(root, "contracts"),
                ValidateAgainstOfficialSchema = true,
            });

            Assert.Equal(GenerationStatus.SchemaInvalid, result.Status);
            Assert.Equal("3.0", result.SchemaVersion);
            Assert.NotEmpty(result.SchemaFindings);
            Assert.False(Directory.Exists(Path.Combine(sdk, "Features")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Validate_ReportsTheSchemaFamilyAndMissingFiles()
    {
        var root = Scratch();
        try
        {
            var valid = CodeGenerator.Validate(WriteSpec(root, ValidSpec));
            Assert.True(valid.Conforms);
            Assert.Equal("3.0", valid.Version);

            var missing = CodeGenerator.Validate(Path.Combine(root, "absent.json"));
            Assert.False(missing.Conforms);
            Assert.NotNull(missing.Error);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private const string ValidSpec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Documents", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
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
                          "items": { "$ref": "#/components/schemas/Document" }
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
              }
            }
          }
        }
        """;

    private static string WriteSpec(string directory, string json)
    {
        var path = Path.Combine(directory, "openapi.json");
        File.WriteAllText(path, json);
        return path;
    }

    private static string Scratch()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "youtrack-generator-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}