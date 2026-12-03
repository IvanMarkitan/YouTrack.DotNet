namespace OpenApiDotNetCodeGen.Tests;

[CollectionDefinition("Console", DisableParallelization = true)]
public sealed class ConsoleCollection
{
}

/// <summary>GEN-01: the library reports through its result and never prints.</summary>
[Collection("Console")]
public sealed class SilenceTests
{
    [Fact]
    public void Generate_AndValidate_WriteNothingToTheConsole()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "youtrack-generator-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var specPath = Path.Combine(root, "openapi.json");
        File.WriteAllText(specPath, Spec);

        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);

            var succeeded = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = specPath,
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });
            Assert.Equal(GenerationStatus.Succeeded, succeeded.Status);

            var validated = CodeGenerator.Validate(specPath);
            Assert.True(validated.Conforms);

            var failed = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = Path.Combine(root, "absent.json"),
                SdkDirectory = Path.Combine(root, "sdk"),
                ContractsDirectory = Path.Combine(root, "contracts"),
            });
            Assert.Equal(GenerationStatus.Failed, failed.Status);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
            Directory.Delete(root, recursive: true);
        }

        Assert.Equal(string.Empty, stdout.ToString());
        Assert.Equal(string.Empty, stderr.ToString());
    }

    private const string Spec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Documents", "version": "1.0" },
          "servers": [ { "url": "https://example.test/api" } ],
          "paths": {
            "/documents": {
              "get": { "responses": { "204": { "description": "ok" } } }
            }
          },
          "components": {
            "schemas": {
              "Document": { "type": "object" }
            }
          }
        }
        """;
}