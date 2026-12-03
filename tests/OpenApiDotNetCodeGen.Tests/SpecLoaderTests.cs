namespace OpenApiDotNetCodeGen.Tests;

using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>Guards the OpenAPI reading rules: 3.1 type arrays, 3.1 <c>$ref</c> siblings and ref resolution.</summary>
public sealed class SpecLoaderTests
{
    [Fact]
    public void Load_Reads31TypeArraysAsNullable()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/schemas/Document" } }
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
                    "properties": {
                      "isbn": { "type": ["string", "null"] },
                      "pages": { "type": ["integer", "null"] },
                      "released": { "type": ["boolean", "null"] },
                      "related": { "type": ["array", "null"], "items": { "$ref": "#/components/schemas/Document" } }
                    }
                  }
                }
              }
            }
            """);

        var document = spec.ByName["Document"];
        Assert.True(document.Properties.Single(property => property.JsonName == "isbn").Nullable);
        Assert.True(document.Properties.Single(property => property.JsonName == "related").Nullable);
        Assert.Equal(
            "array",
            SchemaTypes.Name(document.Properties.Single(property => property.JsonName == "related").Schema));
    }

    [Fact]
    public void Emit_Maps31TypeArraysToNullableTypes()
    {
        var model = EmitModel(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": {
                      "isbn": { "type": ["string", "null"] },
                      "pages": { "type": ["integer", "null"] },
                      "released": { "type": ["boolean", "null"] },
                      "related": { "type": ["array", "null"], "items": { "$ref": "#/components/schemas/Document" } }
                    }
                  }
                }
              }
            }
            """,
            "Document");

        Assert.Contains("public string? Isbn { get; set; }", model);
        Assert.Contains("public int? Pages { get; set; }", model);
        Assert.Contains("public bool? Released { get; set; }", model);
        Assert.Contains("public List<Document>? Related { get; set; }", model);
    }

    [Fact]
    public void Emit_FallsBackToJsonElementForATypeUnion()
    {
        var model = EmitModel(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": { "mixed": { "type": ["string", "integer"] } }
                  }
                }
              }
            }
            """,
            "Document");

        Assert.Contains("public JsonElement? Mixed { get; set; }", model);
    }

    [Fact]
    public void Emit_MapsAUnionSchemaWithoutDescendantsToJsonElement()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Whole": { "oneOf": [{ "type": "string" }] },
                  "Mixed": {
                    "type": "object",
                    "properties": { "id": { "type": "string" } },
                    "oneOf": [{ "type": "string" }]
                  },
                  "Val": { "type": ["string", "integer"] },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "whole": { "$ref": "#/components/schemas/Whole" },
                      "mixed": { "$ref": "#/components/schemas/Mixed" },
                      "val": { "$ref": "#/components/schemas/Val" }
                    }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Whole"].MapsToJsonElement);
        Assert.True(spec.ByName["Mixed"].MapsToJsonElement);
        Assert.True(spec.ByName["Val"].MapsToJsonElement);
        Assert.False(spec.ByName["Holder"].MapsToJsonElement);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public JsonElement? Whole { get; set; }", holder);
        Assert.Contains("public JsonElement? Mixed { get; set; }", holder);
        Assert.Contains("public JsonElement? Val { get; set; }", holder);
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_KeepsADiscriminatedUnionBaseAsAModel()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "discriminator": { "propertyName": "petType" },
                    "oneOf": [{ "$ref": "#/components/schemas/Cat" }]
                  },
                  "Cat": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Pet" },
                      { "type": "object", "properties": { "chases": { "type": "boolean" } } }
                    ]
                  },
                  "Holder": {
                    "type": "object",
                    "properties": { "pet": { "$ref": "#/components/schemas/Pet" } }
                  }
                }
              }
            }
            """);

        Assert.False(spec.ByName["Pet"].MapsToJsonElement);

        var pet = EmitModel(spec, "Pet");
        Assert.Contains("public partial class Pet", pet);
        Assert.Contains("[YouTrackDiscriminator(", pet);
        Assert.Contains("typeof(Cat)", pet);

        var cat = EmitModel(spec, "Cat");
        Assert.Contains("public partial class Cat : Pet", cat);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public Pet? Pet { get; set; }", holder);
    }

    [Fact]
    public void Emit_Keeps30NullableWorking()
    {
        var model = EmitModel(
            """
            {
              "openapi": "3.0.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": { "isbn": { "type": "string", "nullable": true } }
                  }
                }
              }
            }
            """,
            "Document");

        Assert.Contains("public string? Isbn { get; set; }", model);
    }

    [Fact]
    public void Load_ResolvesParameterRequestAndResponseRefs()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents/{documentId}": {
                  "put": {
                    "parameters": [
                      { "$ref": "#/components/parameters/DocumentId" }
                    ],
                    "requestBody": { "$ref": "#/components/requestBodies/DocumentBody" },
                    "responses": {
                      "200": { "$ref": "#/components/responses/DocumentResponse" }
                    }
                  }
                }
              },
              "components": {
                "parameters": {
                  "DocumentId": { "name": "documentId", "in": "path", "required": true, "schema": { "type": "string" } }
                },
                "requestBodies": {
                  "DocumentBody": {
                    "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Document" } } }
                  }
                },
                "responses": {
                  "DocumentResponse": {
                    "description": "ok",
                    "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Document" } } }
                  }
                },
                "schemas": { "Document": { "type": "object", "properties": {} } }
              }
            }
            """);

        Assert.Equal(["documentId"], spec.Operations[0].PathParameters.Select(parameter => parameter.Name));
        Assert.Equal("application/json", spec.Operations[0].Body?.ContentType);
        Assert.NotNull(spec.Operations[0].Response.Schema);
    }

    [Fact]
    public void Load_ReadsA31RefSiblingAsABaseType()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Base": { "type": "object", "properties": { "id": { "type": "string" } } },
                  "Document": {
                    "$ref": "#/components/schemas/Base",
                    "properties": { "title": { "type": "string" } }
                  }
                }
              }
            }
            """);

        Assert.Equal("Base", spec.ByName["Document"].BaseName);
        Assert.Single(spec.ByName["Document"].Properties);
    }

    [Fact]
    public void Load_ToleratesADocumentWithoutPathsOrComponents()
    {
        var spec = Load("""{ "openapi": "3.1.0", "info": { "title": "Hooks", "version": "1.0" } }""");

        Assert.Empty(spec.Schemas);
        Assert.Empty(spec.Operations);
    }

    [Fact]
    public void Emit_SendsArrayQueryParametersOneValuePerEntry()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "tags", "in": "query", "schema": { "type": ["array", "null"], "items": { "type": "string" } } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        Assert.Contains("IReadOnlyList<string>? tags = null", client);
        Assert.Contains(
            """if (tags is not null) foreach (var entry in tags) queryParameters.Add(new("tags", entry));""",
            client);
    }

    [Fact]
    public void Load_ToleratesMalformedShapes()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": {},
              "paths": {
                "/x": {
                  "get": {
                    "parameters": { "a": 1 },
                    "responses": []
                  },
                  "post": {
                    "requestBody": { "content": { "application/json": null } },
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": { "schemas": { "Foo": true } }
            }
            """);

        Assert.Single(spec.Schemas);
        Assert.Empty(spec.ByName["Foo"].Properties);
        Assert.Equal(2, spec.Operations.Count);
        Assert.Equal(Spec.FallbackBaseUrl, spec.DefaultBaseUrl);
    }

    [Fact]
    public void Emit_WritesNumericEnumValuesAsText()
    {
        var model = EmitModel(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": { "level": { "type": "integer", "enum": [1, 2] } }
                  }
                }
              }
            }
            """,
            "Document");

        Assert.Contains("/// <remarks>Allowed values: 1, 2.</remarks>", model);
    }

    private static Spec Load(string json)
    {
        var directory = Scratch();
        try
        {
            var path = Path.Combine(directory, "openapi.json");
            File.WriteAllText(path, json);
            return SpecLoader.Load(path);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static Spec LoadPatched(string json)
    {
        var document = JsonNode.Parse(json)!.AsObject();
        SpecPatcher.Patch(document, new List<string>());
        return SpecLoader.Load(JsonDocument.Parse(document.ToJsonString()));
    }

    [Fact]
    public void Emit_MapsANonSchemaReferenceToJsonElement()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "parameters": {
                  "Page": { "name": "page", "in": "query", "schema": { "type": "integer" } }
                },
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": { "page": { "$ref": "#/components/parameters/Page" } }
                  }
                }
              }
            }
            """);

        var model = EmitModel(spec, "Document");

        Assert.Contains("public JsonElement? Page { get; set; }", model);
        Assert.Contains("#/components/parameters/Page", spec.UntypedReferences);
    }

    [Fact]
    public void Emit_MapsAnExternalReferenceToJsonElement()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": { "extra": { "$ref": "other.json#/Extra" } }
                  }
                }
              }
            }
            """);

        Assert.Contains("public JsonElement? Extra { get; set; }", EmitModel(spec, "Document"));
        Assert.Contains("other.json#/Extra", spec.UntypedReferences);
    }

    [Fact]
    public void Emit_DoesNotInheritFromANonSchemaReference()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "parameters": {
                  "Page": { "name": "page", "in": "query", "schema": { "type": "integer" } }
                },
                "schemas": {
                  "Document": {
                    "$ref": "#/components/parameters/Page",
                    "properties": { "title": { "type": "string" } }
                  }
                }
              }
            }
            """);

        var model = EmitModel(spec, "Document");

        Assert.Contains("public partial class Document\n{", model);
        Assert.Contains("#/components/parameters/Page", spec.UntypedReferences);
    }

    [Fact]
    public void Emit_CopiesThePropertiesOfASiblingBaseAfterTheWrap()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Root": { "type": "object", "properties": { "id": { "type": "string" } } },
                  "Side2": {
                    "type": "object",
                    "properties": { "side2": { "type": "string" } },
                    "required": [ "side2" ]
                  },
                  "Multi": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Root" },
                      { "$ref": "#/components/schemas/Side2", "description": "second base" }
                    ]
                  }
                }
              }
            }
            """);

        var model = EmitModel(spec, "Multi");

        Assert.Equal(["#/components/schemas/Side2"], spec.ByName["Multi"].ExtraBaseReferences);
        Assert.Contains("public partial class Multi : Root", model);
        Assert.Contains("public string Side2 { get; set; } = default!;", model);
    }

    [Fact]
    public void Emit_KeepsTheBaseAndTheOwnPropertiesAfterTheWrap()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Base": { "type": "object", "properties": { "id": { "type": "string" } } },
                  "Part": {
                    "$ref": "#/components/schemas/Base",
                    "properties": { "extra": { "type": "string" } }
                  }
                }
              }
            }
            """);

        var model = EmitModel(spec, "Part");

        Assert.Contains("public partial class Part : Base", model);
        Assert.Contains("public string? Extra { get; set; }", model);
    }

    [Fact]
    public void Emit_CopiesPropertiesOfAdditionalAllOfBases()
    {
        var model = EmitModel(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Left": { "type": "object", "properties": { "left": { "type": "string" } } },
                  "Right": { "type": "object", "properties": { "right": { "type": "string" } } },
                  "Both": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Left" },
                      { "$ref": "#/components/schemas/Right" }
                    ]
                  }
                }
              }
            }
            """,
            "Both");

        Assert.Contains("public partial class Both : Left", model);
        Assert.Contains("public string? Right { get; set; }", model);
        Assert.DoesNotContain("public string? Left { get; set; }", model);
    }

    [Fact]
    public void Emit_UsesJsonElementForAResponseReferenceThatIsNotASchema()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/x": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/parameters/Page" } }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "parameters": {
                  "Page": { "name": "page", "in": "query", "schema": { "type": "integer" } }
                },
                "schemas": {}
              }
            }
            """);

        Assert.Contains("Task<JsonElement> GetXAsync(", client);
    }

    [Fact]
    public void Emit_QualifiesContractTypes()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Document" } } }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Document" } } }
                      }
                    }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object", "properties": {} } } }
            }
            """);

        Assert.Contains("Task<global::YouTrack.DotNet.Contracts.Document> PostDocumentsAsync(", client);
        Assert.Contains("global::YouTrack.DotNet.Contracts.Document body", client);
        Assert.Contains("SendAsync<global::YouTrack.DotNet.Contracts.Document>(request, cancellationToken)", client);
        Assert.DoesNotContain("using YouTrack.DotNet.Contracts;", client);
    }

    [Fact]
    public void Emit_RenamesAParameterThatClashesWithAnEmitterLocal()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "url", "in": "query", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("string? url2 = null", client);
        Assert.Contains("""if (url2 is not null) queryParameters.Add(new("url", url2));""", client);
    }

    [Fact]
    public void Emit_EscapesAParameterNamedAwait()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/things": {
                  "get": {
                    "parameters": [
                      { "name": "await", "in": "query", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("string? @await = null", client);
        Assert.Contains("""if (@await is not null) queryParameters.Add(new("await", @await));""", client);
    }

    [Fact]
    public void Emit_ReturnsJsonElementWithoutNullCoalescing()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/x": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": { "schema": { "type": ["string", "integer"] } }
                        }
                      }
                    }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("Task<JsonElement> GetXAsync(", client);
        Assert.Contains("return await SendAsync<JsonElement>(request, cancellationToken).ConfigureAwait(false);", client);
        Assert.DoesNotContain("?? default!", client);
    }

    private static string EmitModel(string json, string schemaName)
    {
        var spec = Load(json);
        return EmitModel(spec, schemaName);
    }

    private static string EmitModel(Spec spec, string schemaName)
    {
        var directory = Scratch();
        try
        {
            new ModelEmitter(spec, directory).Emit();
            return File.ReadAllText(Directory.GetFiles(directory, $"{schemaName}.g.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string EmitClient(string json)
    {
        var spec = Load(json);
        var names = OperationNaming.Assign(spec.Operations);
        var directory = Scratch();
        try
        {
            new ApiSurfaceEmitter(directory).Emit();
            new ClientEmitter(spec, directory, names).Emit();
            return File.ReadAllText(Directory.GetFiles(directory, "*Client.g.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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