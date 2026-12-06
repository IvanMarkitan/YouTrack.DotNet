using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the draft 2020-12 schema tree a run can write beside the client.</summary>
public sealed class JsonSchemaTests
{
    [Fact]
    public void Generate_WritesEachComponentAsADraft2020SchemaFile()
    {
        var root = Scratch();
        try
        {
            var schemas = Path.Combine(root, "Schemas");
            var result = Generate(
                WriteSpec(root),
                Path.Combine(root, "sdk"),
                Path.Combine(root, "contracts"),
                schemas);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Equal(Path.GetFullPath(schemas), result.JsonSchemaDirectory);
            Assert.Equal(3, result.JsonSchemaCount);

            var invoice = Schema(schemas, "Invoice");
            Assert.Equal(
                "https://json-schema.org/draft/2020-12/schema",
                invoice["$schema"]!.GetValue<string>());

            var properties = invoice["properties"]!.AsObject();
            Assert.Equal(
                new[] { "string", "null" },
                properties["id"]!["type"]!.AsArray().Select(static item => item!.GetValue<string>()));
            Assert.Equal("in_1", properties["id"]!["examples"]![0]!.GetValue<string>());
            Assert.Null(properties["id"]!["example"]);
            Assert.Null(properties["id"]!["nullable"]);

            Assert.Equal(5, properties["total"]!["exclusiveMinimum"]!.GetValue<int>());
            Assert.Null(properties["total"]!["minimum"]);

            Assert.Equal(
                "../Customer/Customer.schema.json",
                properties["customer"]!["$ref"]!.GetValue<string>());
            Assert.Equal(
                "../Customer/Customer.schema.json",
                properties["id"]!["x-expansionResources"]!["oneOf"]![0]!["$ref"]!.GetValue<string>());
            Assert.Equal(
                "#/$defs/Tag",
                properties["tag"]!["$ref"]!.GetValue<string>());

            // A $defs member travels inside its component, so the fragment above still resolves.
            Assert.NotNull(invoice["$defs"]!["Tag"]);

            var customer = Schema(schemas, "Customer");
            Assert.Equal("#", customer["properties"]!["self"]!["$ref"]!.GetValue<string>());

            var payment = Schema(schemas, "Payment");
            Assert.Equal(
                new[] { "../Invoice/Invoice.schema.json", "../Customer/Customer.schema.json" },
                payment["oneOf"]!.AsArray().Select(static item => item!["$ref"]!.GetValue<string>()));

            Assert.DoesNotContain(
                result.Warnings,
                static warning => warning.Contains("$ref", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_DropsTheOpenApiKeywordsADraftSchemaCannotCarry()
    {
        var root = Scratch();
        try
        {
            var schemas = Path.Combine(root, "Schemas");
            var result = Generate(
                WriteSpec(root),
                Path.Combine(root, "sdk"),
                Path.Combine(root, "contracts"),
                schemas);

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            var text = File.ReadAllText(Path.Combine(schemas, "Invoice", "Invoice.schema.json"));
            Assert.DoesNotContain("\"nullable\"", text, StringComparison.Ordinal);
            Assert.DoesNotContain("\"discriminator\"", text, StringComparison.Ordinal);
            Assert.DoesNotContain("\"xml\"", text, StringComparison.Ordinal);
            Assert.DoesNotContain("\"externalDocs\"", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ReplacesThePreviousSchemaTree()
    {
        var root = Scratch();
        try
        {
            var spec = WriteSpec(root);
            var schemas = Path.Combine(root, "Schemas");
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");
            var first = Generate(spec, sdk, contracts, schemas);
            Assert.Equal(GenerationStatus.Succeeded, first.Status);

            var invoice = Path.Combine(schemas, "Invoice", "Invoice.schema.json");
            var before = File.ReadAllText(invoice);
            var stale = Path.Combine(schemas, "Stale", "Stale.schema.json");
            Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
            File.WriteAllText(stale, "{}");

            var second = Generate(spec, sdk, contracts, schemas);

            Assert.Equal(GenerationStatus.Succeeded, second.Status);
            Assert.Equal(first.JsonSchemaCount, second.JsonSchemaCount);
            Assert.False(Directory.Exists(Path.Combine(schemas, "Stale")));
            Assert.Equal(before, File.ReadAllText(invoice));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_WritesNoSchemaTreeUnlessAsked()
    {
        var root = Scratch();
        try
        {
            var sdk = Path.Combine(root, "sdk");
            var contracts = Path.Combine(root, "contracts");
            var result = CodeGenerator.Generate(new GenerationOptions
            {
                SpecPath = WriteSpec(root),
                SdkDirectory = sdk,
                ContractsDirectory = contracts,
                FallbackBaseUrl = "https://acme.test/api/",
            });

            Assert.Equal(GenerationStatus.Succeeded, result.Status);
            Assert.Null(result.JsonSchemaDirectory);
            Assert.Equal(0, result.JsonSchemaCount);
            Assert.Empty(Directory.GetFiles(root, "*.schema.json", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RefusesASchemaTreeThatOverlapsAGeneratedOne()
    {
        var root = Scratch();
        try
        {
            var contracts = Path.Combine(root, "contracts");
            var models = Path.Combine(contracts, "Models");
            var result = Generate(
                WriteSpec(root),
                Path.Combine(root, "sdk"),
                contracts,
                models);

            Assert.Equal(GenerationStatus.Failed, result.Status);
            var overlap = Assert.IsType<GenerationFailure.OverlappingFolder>(result.Failure);
            Assert.Contains("overlaps the generated tree", overlap.Message, StringComparison.Ordinal);
            Assert.False(Directory.Exists(models));

            // The other direction is the same hazard: a parent of the models tree would be moved.
            var parent = Generate(
                WriteSpec(root),
                Path.Combine(root, "sdk"),
                contracts,
                contracts);

            Assert.Equal(GenerationStatus.Failed, parent.Status);
            var parentOverlap = Assert.IsType<GenerationFailure.OverlappingFolder>(parent.Failure);
            Assert.Contains(
                "overlaps the generated tree",
                parentOverlap.Message,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static GenerationResult Generate(
        string spec,
        string sdk,
        string contracts,
        string schemas) =>
        CodeGenerator.Generate(new GenerationOptions
        {
            SpecPath = spec,
            SdkDirectory = sdk,
            ContractsDirectory = contracts,
            FallbackBaseUrl = "https://acme.test/api/",
            JsonSchemaDirectory = schemas,
        });

    private static JsonObject Schema(string directory, string name) =>
        JsonNode.Parse(File.ReadAllText(
            Path.Combine(directory, name, name + ".schema.json")))!.AsObject();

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

    private const string Spec =
        """
        {
          "openapi": "3.0.1",
          "info": { "title": "Acme", "version": "1.0" },
          "servers": [ { "url": "https://acme.test/api/" } ],
          "paths": {},
          "components": {
            "schemas": {
              "Invoice": {
                "type": "object",
                "xml": { "name": "invoice" },
                "externalDocs": { "url": "https://acme.test/invoice" },
                "discriminator": { "propertyName": "kind" },
                "properties": {
                  "id": {
                    "type": "string",
                    "nullable": true,
                    "example": "in_1",
                    "x-expansionResources": {
                      "oneOf": [ { "$ref": "#/components/schemas/Customer" } ]
                    }
                  },
                  "total": { "type": "integer", "minimum": 5, "exclusiveMinimum": true },
                  "customer": { "$ref": "#/components/schemas/Customer" },
                  "tag": { "$ref": "#/components/schemas/Invoice/$defs/Tag" }
                },
                "$defs": {
                  "Tag": { "type": "object", "properties": { "label": { "type": "string" } } }
                }
              },
              "Customer": {
                "type": "object",
                "properties": {
                  "name": { "type": "string" },
                  "self": { "$ref": "#/components/schemas/Customer" }
                }
              },
              "Payment": {
                "oneOf": [
                  { "$ref": "#/components/schemas/Invoice" },
                  { "$ref": "#/components/schemas/Customer" }
                ]
              }
            }
          }
        }
        """;
}