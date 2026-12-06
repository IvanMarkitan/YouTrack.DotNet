namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the model plan: the subtype values are decided, and duplicates renamed, before any file is written.</summary>
public sealed class ModelPlanTests
{
    [Fact]
    public void From_NamesEverySubtypeAndRenamesADuplicateBeforeEmission()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Root": {
                    "type": "object",
                    "discriminator": {
                      "propertyName": "$type",
                      "mapping": { "pet": "#/components/schemas/Cat" }
                    },
                    "properties": { "id": { "type": "string" } }
                  },
                  "Cat": {
                    "allOf": [{ "$ref": "#/components/schemas/Root" }],
                    "properties": { "meow": { "type": "string" } }
                  },
                  "pet": {
                    "allOf": [{ "$ref": "#/components/schemas/Root" }],
                    "properties": { "hiss": { "type": "string" } }
                  },
                  "pet_2": {
                    "allOf": [{ "$ref": "#/components/schemas/Root" }],
                    "properties": { "purr": { "type": "string" } }
                  }
                }
              }
            }
            """);

        var plan = ModelPlan.From(spec);

        var root = plan.Roots["Root"];
        Assert.Equal("$type", root.Property);
        Assert.Equal(
            new[] { ("Root", "Root"), ("Cat", "pet"), ("Pet", "pet_2"), ("Pet2", "pet_2_2") },
            root.Types.Select(static type => (type.Type, type.Value)));
        Assert.Equal(
            new[]
            {
                "duplicate discriminator value 'pet' under Root; using 'pet_2' instead.",
                "duplicate discriminator value 'pet_2' under Root; using 'pet_2_2' instead.",
            },
            root.Warnings);

        // Only a schema with subtypes is a root; a subtype carries no derived attribute of its own.
        Assert.False(plan.Roots.ContainsKey("Cat"));
    }

    private static Spec Load(string json)
    {
        var directory = Path.Combine(Path.GetTempPath(), "opencodegen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "openapi.json");
            File.WriteAllText(path, json);
            return SpecLoader.Load(path).Value;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}