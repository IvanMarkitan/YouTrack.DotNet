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

    [Theory]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":null}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{},"components":null}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{},"components":{"schemas":null}}""")]
    public void Load_ReadsANullContainerAsAbsent(string json)
    {
        var spec = Load(json);

        Assert.Empty(spec.Schemas);
        Assert.Empty(spec.Operations);
    }

    [Fact]
    public void Load_ReadsTheTagHierarchy()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "tags": [
                { "name": "Issue Attachments", "parent": "Issues" },
                { "name": "Issues" },
                { "name": "Issues", "parent": "Elsewhere" },
                { "name": "Orphan", "parent": " " },
                { "name": 7 },
                "Opaque"
              ]
            }
            """);

        Assert.Equal(
            [
                new TagInfo { Name = "Issue Attachments", Parent = "Issues" },
                new TagInfo { Name = "Issues" },
                new TagInfo { Name = "Orphan" },
            ],
            spec.Tags);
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

        Assert.Contains("public string? Isbn { get; init; }", model);
        Assert.Contains("public int? Pages { get; init; }", model);
        Assert.Contains("public bool? Released { get; init; }", model);
        Assert.Contains("public List<Document>? Related { get; init; }", model);
    }

    [Fact]
    public void Emit_TypesATypeUnionAsTheUnionValue()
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

        Assert.Contains("public UnionValue? Mixed { get; init; }", model);
    }

    [Fact]
    public void Emit_TypesAUnionSchemaWithoutDescendantsAsTheUnionValue()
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

        Assert.IsType<SchemaRoot.Union>(spec.ByName["Whole"].Root);
        Assert.IsType<SchemaRoot.Union>(spec.ByName["Mixed"].Root);
        Assert.IsType<SchemaRoot.Union>(spec.ByName["Val"].Root);
        Assert.IsType<SchemaRoot.Class>(spec.ByName["Holder"].Root);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public UnionValue? Whole { get; init; }", holder);
        Assert.Contains("public UnionValue? Mixed { get; init; }", holder);
        Assert.Contains("public UnionValue? Val { get; init; }", holder);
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

        Assert.IsType<SchemaRoot.Class>(spec.ByName["Pet"].Root);

        var pet = EmitModel(spec, "Pet");
        Assert.Contains("public partial record Pet", pet);
        Assert.Contains("[JsonPolymorphic(", pet);
        Assert.Contains("typeof(Cat)", pet);

        var cat = EmitModel(spec, "Cat");
        Assert.Contains("public partial record Cat : Pet", cat);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public Pet? Pet { get; init; }", holder);
    }

    [Fact]
    public void Emit_TypesAUnionOfADiscriminatedHierarchyAsItsBase()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Animal": {
                    "type": "object",
                    "discriminator": { "propertyName": "kind" },
                    "required": ["kind"],
                    "properties": { "kind": { "type": "string" } }
                  },
                  "Cat": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Animal" },
                      { "type": "object", "properties": { "chases": { "type": "boolean" } } }
                    ]
                  },
                  "Dog": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Animal" },
                      { "type": "object", "properties": { "barks": { "type": "boolean" } } }
                    ]
                  },
                  "Pet": {
                    "oneOf": [
                      { "$ref": "#/components/schemas/Cat" },
                      { "$ref": "#/components/schemas/Dog" }
                    ]
                  },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "named": { "$ref": "#/components/schemas/Pet" },
                      "inline": {
                        "anyOf": [
                          { "$ref": "#/components/schemas/Cat" },
                          { "$ref": "#/components/schemas/Dog" }
                        ]
                      }
                    }
                  }
                }
              }
            }
            """);

        Assert.IsType<SchemaRoot.Union>(spec.ByName["Pet"].Root);
        Assert.Equal("Animal", Plan(spec).TypeNameOf("#/components/schemas/Pet"));
        Assert.Equal("Animal", Plan(spec).UnionTypeName(spec.ByName["Pet"].Shape));

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public Animal? Named { get; init; }", holder);
        Assert.Contains("public Animal? Inline { get; init; }", holder);
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_TypesAUnionWithoutADiscriminatedBaseAsTheUnionValue()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Base": {
                    "type": "object",
                    "properties": { "id": { "type": "string" } }
                  },
                  "Left": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Base" },
                      { "type": "object", "properties": { "left": { "type": "boolean" } } }
                    ]
                  },
                  "Right": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Base" },
                      { "type": "object", "properties": { "right": { "type": "boolean" } } }
                    ]
                  },
                  "Shared": {
                    "oneOf": [
                      { "$ref": "#/components/schemas/Left" },
                      { "$ref": "#/components/schemas/Right" }
                    ]
                  },
                  "Inline": {
                    "oneOf": [
                      { "$ref": "#/components/schemas/Left" },
                      { "type": "string" }
                    ]
                  },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "shared": { "$ref": "#/components/schemas/Shared" },
                      "inline": { "$ref": "#/components/schemas/Inline" }
                    }
                  }
                }
              }
            }
            """);

        // The shared base carries no discriminator, and an inline member names no class at all, so
        // neither union has a base to be typed as: both are carried by the document's union type.
        Assert.Equal("UnionValue", Plan(spec).TypeNameOf("#/components/schemas/Shared"));
        Assert.Equal("UnionValue", Plan(spec).TypeNameOf("#/components/schemas/Inline"));

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public UnionValue? Shared { get; init; }", holder);
        Assert.Contains("public UnionValue? Inline { get; init; }", holder);
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_TypesAUnionOfDocumentRootDefsMembersAsTheirBase()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Unions", "version": "1.0" },
              "paths": {},
              "$defs": {
                "Base": {
                  "type": "object",
                  "discriminator": { "propertyName": "kind" },
                  "required": ["kind"],
                  "properties": { "kind": { "type": "string" } }
                },
                "A": {
                  "allOf": [
                    { "$ref": "#/$defs/Base" },
                    { "type": "object", "properties": { "a": { "type": "string" } } }
                  ]
                },
                "B": {
                  "allOf": [
                    { "$ref": "#/$defs/Base" },
                    { "type": "object", "properties": { "b": { "type": "string" } } }
                  ]
                }
              },
              "components": {
                "schemas": {
                  "Doc": {
                    "type": "object",
                    "properties": {
                      "tagged": {
                        "oneOf": [
                          { "$ref": "#/$defs/A" },
                          { "$ref": "#/$defs/B" }
                        ]
                      }
                    }
                  }
                }
              }
            }
            """);

        // A document-root $defs is a schema table like components.schemas, so each member names a
        // class, the subtypes are linked to the base their allOf names, and the union of both is
        // carried by that base's discriminator instead of staying raw JSON.
        Assert.Equal(4, spec.Schemas.Count);
        var doc = EmitModel(spec, "Doc");
        Assert.Contains("public Base? Tagged { get; init; }", doc);
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_TypesAScalarRootByTheTypeNamedAfterIt()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Edges", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Status": { "type": "string", "enum": ["open", "closed"] },
                  "Priority": { "type": "integer" },
                  "Edge": {
                    "type": "object",
                    "required": ["status"],
                    "properties": {
                      "status": { "$ref": "#/components/schemas/Status" },
                      "priority": { "$ref": "#/components/schemas/Priority" },
                      "states": { "type": "array", "items": { "$ref": "#/components/schemas/Status" } }
                    }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Status"].IsScalarRoot);
        Assert.True(spec.ByName["Priority"].IsScalarRoot);
        Assert.False(spec.ByName["Edge"].IsScalarRoot);
        Assert.Null(Plan(spec).TypeNameOf("#/components/schemas/Status"));
        Assert.Empty(spec.UntypedReferences);

        var directory = Scratch();
        try
        {
            Emitted.Write(ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default).Sources);
            var edge = File.ReadAllText(
                Directory.GetFiles(directory, "Edge.cs", SearchOption.AllDirectories).Single());

            Assert.Contains("/// <remarks>Allowed values: open, closed.</remarks>", edge);
            Assert.Contains("public required Status Status { get; init; }", edge);
            Assert.Contains("public Priority? Priority { get; init; }", edge);
            Assert.Contains("public List<Status>? States { get; init; }", edge);

            // Each classless root is carried by a type named after it, so the component's own name
            // is usable as a type: an enum for the texts, a wrapper for the unconstrained number.
            Assert.Single(Directory.GetFiles(directory, "Status.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(directory, "StatusConverter.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(directory, "Priority.cs", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_TypesAnArrayOrAnEnumOnlyRootByTheTypeNamedAfterIt()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Shapes", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Tags": { "type": "array", "items": { "type": "string" } },
                  "Level": { "enum": ["low", "high"] },
                  "Loop": { "type": "array", "items": { "$ref": "#/components/schemas/Loop" } },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "tags": { "$ref": "#/components/schemas/Tags" },
                      "level": { "$ref": "#/components/schemas/Level" },
                      "loop": { "$ref": "#/components/schemas/Loop" }
                    }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Tags"].IsScalarRoot);
        Assert.True(spec.ByName["Level"].IsScalarRoot);
        Assert.True(spec.ByName["Loop"].IsScalarRoot);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public Tags? Tags { get; init; }", holder);
        Assert.Contains("/// <remarks>Allowed values: low, high.</remarks>", holder);
        Assert.Contains("public Level? Level { get; init; }", holder);
        Assert.Contains("public Loop? Loop { get; init; }", holder);
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_TypesAMapRootAndAnInlineMapByItsValueSchema()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Maps", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "type": "object", "properties": { "name": { "type": "string" } } },
                  "Labels": { "type": "object", "additionalProperties": { "type": "string" } },
                  "Pets": { "type": "object", "additionalProperties": { "$ref": "#/components/schemas/Pet" } },
                  "Open": { "type": "object", "additionalProperties": true },
                  "Loop": { "type": "object", "additionalProperties": { "$ref": "#/components/schemas/Loop" } },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "labels": { "$ref": "#/components/schemas/Labels" },
                      "inline": { "type": "object", "additionalProperties": { "type": "number" } },
                      "pets": { "$ref": "#/components/schemas/Pets" },
                      "open": { "$ref": "#/components/schemas/Open" },
                      "loop": { "$ref": "#/components/schemas/Loop" },
                      "rows": {
                        "type": "array",
                        "items": { "type": "object", "additionalProperties": { "type": "boolean" } }
                      }
                    }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Labels"].IsScalarRoot);
        Assert.True(spec.ByName["Pets"].IsScalarRoot);
        Assert.True(spec.ByName["Open"].IsScalarRoot);
        Assert.True(spec.ByName["Loop"].IsScalarRoot);
        Assert.False(spec.ByName["Holder"].IsScalarRoot);
        Assert.Null(Plan(spec).TypeNameOf("#/components/schemas/Labels"));
        Assert.Empty(spec.UntypedReferences);

        var directory = Scratch();
        try
        {
            Emitted.Write(ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default).Sources);
            var holder = File.ReadAllText(
                Directory.GetFiles(directory, "Holder.cs", SearchOption.AllDirectories).Single());

            Assert.Contains("using System.Collections.Generic;", holder);
            Assert.Contains("public Labels? Labels { get; init; }", holder);
            Assert.Contains("public Dictionary<string, double>? Inline { get; init; }", holder);
            Assert.Contains("public Pets? Pets { get; init; }", holder);
            Assert.Contains("public Open? Open { get; init; }", holder);
            Assert.Contains("public Loop? Loop { get; init; }", holder);
            Assert.Contains("public List<Dictionary<string, bool>>? Rows { get; init; }", holder);

            // Each map root carries a type named after it, so a recursive map names itself through
            // the wrapper's JSON value rather than through a shape that would have to spell the map.
            Assert.Single(Directory.GetFiles(directory, "Labels.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(directory, "Pets.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(directory, "Open.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(directory, "Loop.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(directory, "Pet.cs", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_TypesAMapRootAtABodyAndAResponseByItsValueSchema()
    {
        var spec = Load(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Map roots", "version": "1.0" },
              "paths": {
                "/maps/body-map": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Labels" } } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/body-inline-map": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": {
                          "schema": { "type": "object", "additionalProperties": { "type": "number" } }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/body-map-of-model": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Pets" } } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/body-mixed": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Mixed" } } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/body-open": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Open" } } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/body-loop": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Loop" } } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/body-nested": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Nested" } } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/form-map": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/x-www-form-urlencoded": {
                          "schema": { "$ref": "#/components/schemas/Labels" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/maps/resp-map": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "d",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Labels" } } }
                      }
                    }
                  }
                },
                "/maps/resp-inline-map": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "d",
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "object",
                              "additionalProperties": { "type": "integer", "format": "int64" }
                            }
                          }
                        }
                      }
                    }
                  }
                },
                "/maps/resp-map-of-model": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "d",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Pets" } } }
                      }
                    }
                  }
                },
                "/maps/q-map": {
                  "get": {
                    "parameters": [
                      { "name": "q", "in": "query", "schema": { "$ref": "#/components/schemas/Labels" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Pet": { "type": "object", "properties": { "name": { "type": "string" } } },
                  "Labels": { "type": "object", "additionalProperties": { "type": "string" } },
                  "Pets": { "type": "object", "additionalProperties": { "$ref": "#/components/schemas/Pet" } },
                  "Nested": { "type": "object", "additionalProperties": { "$ref": "#/components/schemas/Labels" } },
                  "Open": { "type": "object", "additionalProperties": true },
                  "Loop": { "type": "object", "additionalProperties": { "$ref": "#/components/schemas/Loop" } },
                  "Mixed": {
                    "type": "object",
                    "properties": { "id": { "type": "string" } },
                    "additionalProperties": { "type": "number" }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Labels"].IsScalarRoot);
        Assert.True(spec.ByName["Pets"].IsScalarRoot);
        Assert.True(spec.ByName["Nested"].IsScalarRoot);
        Assert.Empty(spec.UntypedReferences);

        var api = EmitApi(spec, "Maps");
        Assert.Contains("Contracts.Labels body,", api);
        Assert.Contains("Dictionary<string, double> body,", api);
        Assert.Contains("Contracts.Pets body,", api);
        Assert.Contains("Contracts.Nested body,", api);
        Assert.Contains("Contracts.Open body,", api);
        Assert.Contains("Contracts.Loop body,", api);
        Assert.Contains("Contracts.Mixed body,", api);
        Assert.Contains("Task<ApiResponse<Contracts.Labels>> GetMapsRespMapAsync(", api);
        Assert.Contains("Task<ApiResponse<Dictionary<string, long>>> GetMapsRespInlineMapAsync(", api);
        Assert.Contains("Task<ApiResponse<Contracts.Pets>> GetMapsRespMapOfModelAsync(", api);

        // A map is a container the client can send or read; an object query parameter is one value
        // on the wire, so the parameter position keeps its string.
        Assert.Contains("string? q = null,", api);

        var client = EmitClient(spec);
        Assert.Contains("request.Content = JsonBody(body);", client);
        Assert.Contains("request.Content = FormBody(body);", client);
    }

    [Fact]
    public void Emit_CarriesABooleanRootByAWrapperNamedAfterIt()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Booleans", "version": "1.0" },
              "paths": {
                "/x": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "d",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Anything" } } }
                      }
                    }
                  }
                },
                "/y": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Nothing" } } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Anything": true,
                  "Nothing": false,
                  "Doc": {
                    "type": "object",
                    "properties": {
                      "anything": { "$ref": "#/components/schemas/Anything" },
                      "nothing": { "$ref": "#/components/schemas/Nothing" }
                    }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Anything"].IsScalarRoot);
        Assert.True(spec.ByName["Nothing"].IsScalarRoot);
        Assert.Null(Plan(spec).TypeNameOf("#/components/schemas/Anything"));
        Assert.Null(Plan(spec).TypeNameOf("#/components/schemas/Nothing"));
        Assert.Empty(spec.UntypedReferences);

        var directory = Scratch();
        try
        {
            Emitted.Write(ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default).Sources);
            var doc = File.ReadAllText(
                Directory.GetFiles(directory, "Doc.cs", SearchOption.AllDirectories).Single());

            Assert.Contains("public Anything? Anything { get; init; }", doc);
            Assert.Contains("public Nothing? Nothing { get; init; }", doc);

            // A boolean schema admits every value or none, so the root is a documented raw value
            // carried by a type named after it rather than the shape typed at each use site.
            Assert.Single(Directory.GetFiles(directory, "Anything.cs", SearchOption.AllDirectories));
            Assert.Single(Directory.GetFiles(directory, "Nothing.cs", SearchOption.AllDirectories));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        Assert.Contains("Task<ApiResponse<Contracts.Anything>> GetXAsync(", EmitApi(spec, "X"));
        Assert.Contains("Contracts.Nothing body", EmitApi(spec, "Y"));
    }

    [Fact]
    public void Emit_KeepsAMapWithFixedPropertiesAsAClass()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Maps", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Mixed": {
                    "type": "object",
                    "properties": { "id": { "type": "string" } },
                    "additionalProperties": { "type": "number" }
                  },
                  "Closed": { "type": "object", "additionalProperties": false }
                }
              }
            }
            """);

        Assert.False(spec.ByName["Mixed"].IsScalarRoot);
        Assert.False(spec.ByName["Closed"].IsScalarRoot);

        var mixed = EmitModel(spec, "Mixed");
        Assert.Contains("public partial record Mixed", mixed);
        Assert.Contains("public string? Id { get; init; }", mixed);
        Assert.DoesNotContain("Dictionary<", mixed);
    }

    [Fact]
    public void Emit_MarksDeprecatedSchemasPropertiesAndOperationsObsolete()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Deprecations", "version": "1.0" },
              "paths": {
                "/things": {
                  "get": {
                    "deprecated": true,
                    "responses": { "204": { "description": "done" } }
                  },
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json": {
                          "schema": {
                            "type": "object",
                            "deprecated": true,
                            "properties": { "id": { "type": "string" } }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Legacy": {
                    "type": "object",
                    "deprecated": true,
                    "properties": { "value": { "type": "string" } }
                  },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "legacy": { "$ref": "#/components/schemas/Legacy" },
                      "own": { "type": "string", "deprecated": true },
                      "live": { "type": "string" }
                    }
                  },
                  "Live": {
                    "type": "object",
                    "properties": { "name": { "type": "string" } }
                  }
                }
              }
            }
            """);

        const string obsolete = "[Obsolete(\"Deprecated by the OpenAPI document.\")]";

        Assert.True(spec.ByName["Legacy"].Deprecated);
        Assert.False(spec.ByName["Holder"].Deprecated);
        Assert.True(spec.ByName["PostThingsRequest"].Deprecated);
        Assert.True(spec.Operations.Single(static operation => operation.Verb == "get").Deprecated);
        Assert.False(spec.Operations.Single(static operation => operation.Verb == "post").Deprecated);

        var legacy = EmitModel(spec, "Legacy");
        Assert.Contains("#pragma warning disable CS0618", legacy);
        Assert.Contains($"{obsolete}\npublic partial record Legacy", legacy);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("#pragma warning disable CS0618", holder);
        Assert.Equal(2, holder.Split(obsolete).Length - 1);
        Assert.Contains($"{obsolete}\n    [JsonPropertyName(\"legacy\")]\n    public Legacy? Legacy", holder);
        Assert.Contains($"{obsolete}\n    [JsonPropertyName(\"own\")]\n    public string? Own", holder);
        Assert.Contains("[JsonPropertyName(\"live\")]\n    public string? Live", holder);
        Assert.DoesNotContain("#pragma warning disable CS0618", EmitModel(spec, "Live"));

        var body = EmitModel(spec, "PostThingsRequest");
        Assert.Contains("#pragma warning disable CS0618", body);
        Assert.Contains($"{obsolete}\npublic partial record PostThingsRequest", body);

        var client = EmitClient(spec);
        Assert.Contains("#pragma warning disable CS0618", client);
        Assert.Equal(1, client.Split(obsolete).Length - 1);
        Assert.Contains($"{obsolete}\n    public async Task<ApiResponse> GetThingsAsync(", client);
        Assert.Contains("public async Task<ApiResponse> PostThingsAsync(", client);

        var api = EmitApi(spec, "Things");
        Assert.Contains("#pragma warning disable CS0618", api);
        Assert.Equal(1, api.Split(obsolete).Length - 1);
        Assert.Contains($"{obsolete}\n    Task<ApiResponse> GetThingsAsync(", api);
    }

    [Fact]
    public void Emit_RemarksAReferenceToAReadOnlyRootAsReadOnly()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Locks", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Locked": {
                    "type": "object",
                    "readOnly": true,
                    "properties": { "stamp": { "type": "string" } }
                  },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "lock": { "$ref": "#/components/schemas/Locked" },
                      "own": { "type": "string", "readOnly": true }
                    }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Locked"].ReadOnly);
        Assert.False(spec.ByName["Holder"].ReadOnly);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public Locked? Lock { get; init; }", holder);
        Assert.Contains("public string? Own { get; init; }", holder);
        Assert.Equal(2, holder.Split("/// <remarks>Read-only.</remarks>").Length - 1);
    }

    [Fact]
    public void Emit_RemarksAReadOnlyRootTheTypeFollowsThroughAllOfAndABase()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Locks", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Locked": {
                    "type": "object",
                    "readOnly": true,
                    "properties": { "code": { "type": "string" } }
                  },
                  "LockBase": {
                    "type": "object",
                    "readOnly": true,
                    "properties": { "stamp": { "type": "string" } }
                  },
                  "Derived": {
                    "allOf": [{ "$ref": "#/components/schemas/LockBase" }],
                    "properties": { "extra": { "type": "string" } }
                  },
                  "SideBase": {
                    "type": "object",
                    "readOnly": true,
                    "properties": { "side": { "type": "string" } }
                  },
                  "Composed": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Plain" },
                      { "$ref": "#/components/schemas/SideBase" }
                    ]
                  },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "described": {
                        "$ref": "#/components/schemas/Locked",
                        "description": "The patch wraps the sibling into allOf."
                      },
                      "explicit": { "allOf": [{ "$ref": "#/components/schemas/Locked" }] },
                      "derived": { "$ref": "#/components/schemas/Derived" },
                      "composed": { "$ref": "#/components/schemas/Composed" },
                      "plain": { "$ref": "#/components/schemas/Plain" }
                    }
                  },
                  "Plain": {
                    "type": "object",
                    "properties": { "note": { "type": "string" } }
                  }
                }
              }
            }
            """);

        var holder = EmitModel(spec, "Holder");

        // The remark follows the reference the type follows, however the patch spelled it.
        Assert.Contains("public Locked? Described { get; init; }", holder);
        Assert.Contains("Read-only.</remarks>\n    [JsonPropertyName(\"described\")]", holder);
        Assert.Contains("Read-only.</remarks>\n    [JsonPropertyName(\"explicit\")]", holder);
        Assert.Contains("Read-only.</remarks>\n    [JsonPropertyName(\"derived\")]", holder);
        Assert.Contains("Read-only.</remarks>\n    [JsonPropertyName(\"composed\")]", holder);
        Assert.Equal(4, holder.Split("/// <remarks>Read-only.</remarks>").Length - 1);
        Assert.Contains("[JsonPropertyName(\"plain\")]", holder);
        Assert.DoesNotContain("Read-only.</remarks>\n    [JsonPropertyName(\"plain\")]", holder);
    }

    [Fact]
    public void Emit_RemarksAReferenceToAWriteOnlyRootAsWriteOnly()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Secrets", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Secret": {
                    "type": "object",
                    "writeOnly": true,
                    "properties": { "value": { "type": "string" } }
                  },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "secret": { "$ref": "#/components/schemas/Secret" },
                      "own": { "type": "string", "writeOnly": true }
                    }
                  }
                }
              }
            }
            """);

        Assert.True(spec.ByName["Secret"].WriteOnly);
        Assert.False(spec.ByName["Holder"].WriteOnly);

        var holder = EmitModel(spec, "Holder");
        Assert.Contains("public Secret? Secret { get; init; }", holder);
        Assert.Contains("public string? Own { get; init; }", holder);
        Assert.Equal(2, holder.Split("/// <remarks>Write-only.</remarks>").Length - 1);
    }

    [Fact]
    public void Emit_RemarksAWriteOnlyRootTheTypeFollowsThroughAllOfAndABase()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Secrets", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Secret": {
                    "type": "object",
                    "writeOnly": true,
                    "properties": { "code": { "type": "string" } }
                  },
                  "SecretBase": {
                    "type": "object",
                    "writeOnly": true,
                    "properties": { "stamp": { "type": "string" } }
                  },
                  "Derived": {
                    "allOf": [{ "$ref": "#/components/schemas/SecretBase" }],
                    "properties": { "extra": { "type": "string" } }
                  },
                  "SideBase": {
                    "type": "object",
                    "writeOnly": true,
                    "properties": { "side": { "type": "string" } }
                  },
                  "Composed": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Plain" },
                      { "$ref": "#/components/schemas/SideBase" }
                    ]
                  },
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "described": {
                        "$ref": "#/components/schemas/Secret",
                        "description": "The patch wraps the sibling into allOf."
                      },
                      "explicit": { "allOf": [{ "$ref": "#/components/schemas/Secret" }] },
                      "derived": { "$ref": "#/components/schemas/Derived" },
                      "composed": { "$ref": "#/components/schemas/Composed" },
                      "plain": { "$ref": "#/components/schemas/Plain" }
                    }
                  },
                  "Plain": {
                    "type": "object",
                    "properties": { "note": { "type": "string" } }
                  }
                }
              }
            }
            """);

        var holder = EmitModel(spec, "Holder");

        // The remark follows the reference the type follows, however the patch spelled it.
        Assert.Contains("public Secret? Described { get; init; }", holder);
        Assert.Contains("Write-only.</remarks>\n    [JsonPropertyName(\"described\")]", holder);
        Assert.Contains("Write-only.</remarks>\n    [JsonPropertyName(\"explicit\")]", holder);
        Assert.Contains("Write-only.</remarks>\n    [JsonPropertyName(\"derived\")]", holder);
        Assert.Contains("Write-only.</remarks>\n    [JsonPropertyName(\"composed\")]", holder);
        Assert.Equal(4, holder.Split("/// <remarks>Write-only.</remarks>").Length - 1);
        Assert.Contains("[JsonPropertyName(\"plain\")]", holder);
        Assert.DoesNotContain("Write-only.</remarks>\n    [JsonPropertyName(\"plain\")]", holder);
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

        Assert.Contains("public string? Isbn { get; init; }", model);
    }

    [Fact]
    public void Emit_DropsTheExtensionPrefixFromAPropertyName()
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
                      "x-legacy-name": { "type": "string" },
                      "x-expansionResources": { "type": "string" }
                    }
                  }
                }
              }
            }
            """,
            "Document");

        Assert.Contains("[JsonPropertyName(\"x-legacy-name\")]", model);
        Assert.Contains("public string? LegacyName { get; init; }", model);
        Assert.Contains("public string? ExpansionResources { get; init; }", model);
        Assert.DoesNotContain("XLegacyName", model);
    }

    [Fact]
    public void Emit_SeparatesAStrippedPropertyFromTheBareName()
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
                      "x-id": { "type": "string" },
                      "id": { "type": "string" }
                    }
                  }
                }
              }
            }
            """,
            "Document");

        Assert.Contains("[JsonPropertyName(\"x-id\")]", model);
        Assert.Contains("public string? Id { get; init; }", model);
        Assert.Contains("public string? Id_ { get; init; }", model);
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
    public void Load_KeepsASchemaLessRepresentationApartFromNoContent()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/schema-less": {
                  "get": {
                    "responses": {
                      "200": { "description": "ok", "content": { "application/json": { } } }
                    }
                  }
                },
                "/empty": {
                  "get": {
                    "responses": {
                      "200": { "description": "ok", "content": { } }
                    }
                  }
                },
                "/none": {
                  "get": {
                    "responses": {
                      "204": { "description": "done" }
                    }
                  }
                }
              }
            }
            """);

        var schemaLess = spec.Operations.Single(operation => operation.Path == "/schema-less");
        Assert.True(schemaLess.Response.HasContent);
        Assert.Null(schemaLess.Response.Schema);
        Assert.Equal("application/json", schemaLess.Response.ContentType);
        Assert.False(spec.Operations.Single(operation => operation.Path == "/empty").Response.HasContent);
        Assert.False(spec.Operations.Single(operation => operation.Path == "/none").Response.HasContent);
    }

    [Fact]
    public void Load_ReadsABinarySchemaUnderANonOctetMediaType()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/upload-png": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "image/png": { "schema": { "type": "string", "format": "binary" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/upload-pdf": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/pdf": { "schema": { "type": "string", "format": "binary" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/upload-text": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "text/plain": { "schema": { "type": "string" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/upload-json": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json": { "schema": { "type": "string", "format": "binary" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        BodyKind? KindOf(string path) =>
            spec.Operations.Single(operation => operation.Path == path).Body?.Kind;

        Assert.Equal(BodyKind.Binary, KindOf("/upload-png"));
        Assert.Equal(BodyKind.Binary, KindOf("/upload-pdf"));
        Assert.Equal(BodyKind.Text, KindOf("/upload-text"));
        Assert.Equal(BodyKind.Json, KindOf("/upload-json"));
    }

    [Fact]
    public void Load_ResolvesAParameterRefIntoAnArray()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "q", "in": "query", "schema": { "type": "string" } }
                    ],
                    "responses": { "200": { "description": "ok" } }
                  },
                  "post": {
                    "parameters": [
                      { "$ref": "#/paths/~1documents/get/parameters/0" }
                    ],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """);

        var post = Assert.Single(spec.Operations, operation => operation.Verb == "post");
        Assert.Equal(["q"], post.QueryParameters.Select(parameter => parameter.Name));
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
            """if (tags is not null) foreach (var tagsEntry in tags) queryParameters.Add(new("tags", tagsEntry));""",
            client);
    }

    [Fact]
    public void Emit_TextsArrayQueryParametersByTheirItemType()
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
                      { "name": "ids", "in": "query", "schema": { "type": "array", "items": { "type": "integer" } } },
                      { "name": "limits", "in": "query", "schema": { "type": "array", "items": { "type": "integer", "format": "int64" } } },
                      { "name": "flags", "in": "query", "schema": { "type": "array", "items": { "type": "boolean" } } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        Assert.Contains(
            """if (ids is not null) foreach (var idsEntry in ids) queryParameters.Add(new("ids", idsEntry.ToString(CultureInfo.InvariantCulture)));""",
            client);
        Assert.Contains(
            """if (limits is not null) foreach (var limitsEntry in limits) queryParameters.Add(new("limits", limitsEntry.ToString(CultureInfo.InvariantCulture)));""",
            client);
        Assert.Contains(
            """if (flags is not null) foreach (var flagsEntry in flags) queryParameters.Add(new("flags", (flagsEntry ? "true" : "false")));""",
            client);
    }

    [Fact]
    public void Emit_WritesADeepObjectQueryParameterAsOnePairPerEntry()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "filter", "in": "query", "style": "deepObject", "schema": { "type": "object", "properties": { "state": { "type": "string" } } } },
                      { "name": "labels", "in": "query", "style": "deepObject", "schema": { "type": "object", "additionalProperties": { "type": "string" } } },
                      { "name": "scope", "in": "query", "required": true, "style": "deepObject", "schema": { "type": "object", "properties": { "project": { "type": "string" } } } },
                      { "name": "plain", "in": "query", "schema": { "type": "object", "additionalProperties": { "type": "string" } } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);
        var client = EmitClient(spec);
        var record = EmitParameters(spec);

        Assert.Contains("IReadOnlyDictionary<string, string?>? Filter { get; init; } = null;", record);
        Assert.Contains("IReadOnlyDictionary<string, string?>? Labels { get; init; } = null;", record);
        Assert.Contains("public required IReadOnlyDictionary<string, string?> Scope { get; init; }", record);
        Assert.Contains("string? Plain { get; init; } = null;", record);
        Assert.Contains(
            """if (parameters.Filter is not null) foreach (var entry in parameters.Filter) queryParameters.Add(new("filter[" + entry.Key + "]", entry.Value));""",
            client);
        Assert.Contains(
            """if (parameters.Labels is not null) foreach (var entry in parameters.Labels) queryParameters.Add(new("labels[" + entry.Key + "]", entry.Value));""",
            client);
    }

    [Fact]
    public void Emit_WrapsEveryResponseInAnEnvelope()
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
                        "headers": { "X-Total-Count": { "schema": { "type": "integer" } } },
                        "content": {
                          "application/json": {
                            "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Doc" } }
                          }
                        }
                      }
                    }
                  }
                },
                "/documents/{id}": {
                  "delete": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": {
                      "204": {
                        "description": "done",
                        "headers": { "X-Rate": { "schema": { "type": "integer" } } }
                      }
                    }
                  }
                },
                "/documents/plain": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } } }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } }
              }
            }
            """);
        var client = EmitClient(spec);

        Assert.Contains(
            "public async Task<ApiResponse<IReadOnlyList<Contracts.Doc>>> GetDocumentsAsync(",
            client);
        Assert.Contains(
            "return await SendArrayEnvelopeAsync<Contracts.Doc>(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);",
            client);

        Assert.Contains("public async Task<ApiResponse> DeleteDocumentsByIdAsync(", client);
        Assert.Contains(
            "return await SendEnvelopeAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);",
            client);

        // A response that declares no header is wrapped the same way, so the status code is
        // always available and the two paths never differ.
        Assert.Contains(
            "public async Task<ApiResponse<Contracts.Doc>> GetDocumentsPlainAsync(",
            client);
        Assert.Contains(
            "return await SendRequiredEnvelopeAsync<Contracts.Doc>(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);",
            client);
    }

    /// <summary>
    /// A document whose selected response declares one header inline and one it reaches through a
    /// <c>$ref</c> into <c>components.headers</c>.
    /// </summary>
    private const string DeclaredHeaders =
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
                    "headers": {
                      "X-Total-Count": { "required": true, "schema": { "type": "integer" } },
                      "X-Rate-Limit": { "$ref": "#/components/headers/RateLimit" }
                    },
                    "content": {
                      "application/json": {
                        "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Doc" } }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } },
            "headers": {
              "RateLimit": {
                "description": "Requests left in the window.",
                "schema": { "type": "integer", "format": "int64" }
              }
            }
          }
        }
        """;

    [Fact]
    public void Emit_TypesEveryDeclaredResponseHeader()
    {
        var headers = EmitResponseHeaders(Load(DeclaredHeaders));

        // One typed member per declared header, and the schema a $ref names types its member the
        // way an inline schema does.
        Assert.Contains("public sealed record GetDocumentsResponseHeaders", headers);
        Assert.Contains("public required int XTotalCount { get; init; }", headers);
        Assert.Contains("public long? XRateLimit { get; init; }", headers);
        Assert.Contains("/// <summary>The <c>X-Total-Count</c> response header.</summary>", headers);
        Assert.Contains("/// <summary>Requests left in the window.</summary>", headers);

        // The record reads the wire text the envelope carries: a required header straight from the
        // map, and an optional one only when the server sent it.
        Assert.Contains(
            """XTotalCount = int.Parse(headers["X-Total-Count"], CultureInfo.InvariantCulture),""",
            headers);
        Assert.Contains(
            """XRateLimit = headers.TryGetValue("X-Rate-Limit", out var xRateLimit) ? long.Parse(xRateLimit, CultureInfo.InvariantCulture) : null""",
            headers);
        Assert.Contains(
            "public static GetDocumentsResponseHeaders Read(IReadOnlyDictionary<string, string> headers) => new()",
            headers);
        Assert.Contains("using System.Globalization;", headers);
    }

    [Fact]
    public void Emit_PointsTheOperationAtItsResponseHeadersRecord()
    {
        var api = EmitApi(Load(DeclaredHeaders));

        Assert.Contains(
            """/// <remarks>HTTP GET /documents. The response headers are read as <see cref="Contracts.GetDocumentsResponseHeaders"/>.</remarks>""",
            api);

        var plain = EmitApi(Load(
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
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } } }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } }
              }
            }
            """));

        // A response that declares no header keeps the remark it always had.
        Assert.Contains("/// <remarks>HTTP GET /documents.</remarks>", plain);
        Assert.DoesNotContain("response headers are read as", plain);
    }

    /// <summary>
    /// A document whose one response links to an operation the same document declares, supplying
    /// that call one path parameter from the response body.
    /// </summary>
    private const string DeclaredLink =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Issues", "version": "1.0" },
          "paths": {
            "/issues": {
              "get": {
                "operationId": "listIssues",
                "responses": {
                  "200": {
                    "description": "ok",
                    "links": {
                      "latest": {
                        "operationId": "getIssue",
                        "parameters": { "id": "$response.body#/0/id" },
                        "description": "The newest issue."
                      }
                    },
                    "content": {
                      "application/json": {
                        "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Issue" } }
                      }
                    }
                  }
                }
              }
            },
            "/issues/{id}": {
              "get": {
                "operationId": "getIssue",
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Issue" } } }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": { "Issue": { "type": "object", "properties": { "id": { "type": "string" } } } }
          }
        }
        """;

    [Fact]
    public void Load_ReadsOneLinkIntoItsTargetAndParameters()
    {
        var spec = Load(DeclaredLink);
        var operation = Assert.Single(spec.Operations, operation => operation.OperationId == "listIssues");
        var link = Assert.Single(operation.Response.Links);

        Assert.Equal("latest", link.Name);
        Assert.Equal("getIssue", link.OperationId);
        Assert.Null(link.OperationRef);
        Assert.Equal("The newest issue.", link.Description);
        var parameter = Assert.Single(link.Parameters);
        Assert.Equal("id", parameter.Name);
        Assert.Equal("$response.body#/0/id", parameter.Value);
    }

    [Fact]
    public void Emit_NamesTheTargetAndParametersOfOneLink()
    {
        var routes = EmitLinks(Load(DeclaredLink));

        Assert.Contains("public static class ListIssuesLinks", routes);
        Assert.Contains("public const string Latest = \"LatestFromListIssuesAsync\";", routes);
        Assert.Contains("<c>GET /issues/{id}</c>", routes);
        Assert.Contains("It supplies <c>id</c> as <c>$response.body#/0/id</c>.", routes);
        Assert.Contains("The newest issue.", routes);
    }

    [Fact]
    public void Emit_KeepsTheOperationReferenceOfALinkIntoAnotherDocument()
    {
        var routes = EmitLinks(Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Issues", "version": "1.0" },
              "paths": {
                "/issues": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "links": { "other": { "operationRef": "other.json#/paths/~1issues/get" } }
                      }
                    }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Contains("public static class GetIssuesLinks", routes);
        Assert.Contains(
            "public const string Other = \"other.json#/paths/~1issues/get\";",
            routes);
        Assert.Contains("as the document writes it", routes);
    }

    /// <summary>A document whose one operation declares one callback the server delivers to.</summary>
    private const string DeclaredCallback =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Subscriptions", "version": "1.0" },
          "paths": {
            "/subscriptions": {
              "post": {
                "callbacks": {
                  "onEvent": {
                    "{$request.body#/callbackUrl}": {
                      "post": {
                        "requestBody": {
                          "content": {
                            "application/json": {
                              "schema": {
                                "type": "object",
                                "required": ["eventId"],
                                "properties": { "eventId": { "type": "string" } }
                              }
                            }
                          }
                        },
                        "responses": { "204": { "description": "ok" } }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "done" } }
              }
            }
          },
          "components": { "schemas": {} }
        }
        """;

    /// <summary>A document whose root declares one webhook the server sends to its host.</summary>
    private const string DeclaredWebhook =
        """
        {
          "openapi": "3.1.0",
          "info": { "title": "Deliveries", "version": "1.0" },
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
            }
          },
          "components": { "schemas": {} }
        }
        """;

    private const string DeclaredSequence =
        """
        {
          "openapi": "3.2.0",
          "info": { "title": "Events", "version": "1.0" },
          "paths": {
            "/events": {
              "post": {
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                      "itemSchema": {
                        "type": "object",
                        "required": [ "name" ],
                        "properties": { "name": { "type": "string" } }
                      },
                      "prefixEncoding": [ { "contentType": "application/vnd.start+json" } ],
                      "itemEncoding": { "contentType": "application/vnd.event+json" }
                    }
                  }
                },
                "responses": { "204": { "description": "accepted" } }
              }
            }
          }
        }
        """;

    [Fact]
    public void Load_ReadsOneMediaTypeThatDeclaresItsEntries()
    {
        var spec = Load(DeclaredSequence);
        var body = Assert.Single(spec.Operations).Body;

        Assert.NotNull(body);
        Assert.True(body!.IsSequence);
        Assert.Equal(JsonValueKind.Object, body.ItemSchema.ValueKind);
        Assert.Equal(JsonValueKind.Array, body.PrefixEncoding.ValueKind);
        Assert.Equal(JsonValueKind.Object, body.ItemEncoding.ValueKind);

        // The entry is a model of its own, registered where the document wrote its schema.
        Assert.Equal("PostEventsRequestItem", body.Model);
        Assert.Contains(spec.Schemas, schema => schema.Name == "PostEventsRequestItem");
    }

    [Fact]
    public void Emit_TypesTheSequenceEntryAndDescribesItsEncoding()
    {
        var spec = Load(DeclaredSequence);

        var client = EmitClient(spec);
        Assert.Contains("List<Contracts.PostEventsRequestItem> body", client);
        Assert.Contains("request.Content = JsonBody(body);", client);

        // The entry model is what the body parameter is typed by, so the body is its list.
        var api = EmitApi(spec);
        Assert.Contains("The request body is a sequence of entries, the first of which is written with the prefix encoding.", api);
        Assert.Contains("Each remaining entry is written as application/vnd.event+json.", api);
    }

    [Fact]
    public void Load_ReadsOneWebhookIntoItsPayload()
    {
        var spec = Load(DeclaredWebhook);
        var webhook = Assert.Single(spec.Webhooks);

        Assert.Equal("newIssue", webhook.Name);
        Assert.Equal("post", webhook.Operation.Verb);
        Assert.Equal("newIssue", webhook.Operation.Path);
        Assert.Equal("NewIssuePayload", webhook.Operation.Body?.Model);
        Assert.Contains(spec.Schemas, schema => schema.Name == "NewIssuePayload");

        // A webhook is received rather than called, so it names no client method.
        Assert.Empty(spec.Operations);
    }

    [Fact]
    public void Emit_NamesThePayloadAndReceiverOfOneWebhook()
    {
        var receiver = EmitWebhookReceivers(Load(DeclaredWebhook));

        Assert.Contains("public interface INewIssueReceiver", receiver);
        Assert.Contains("void Receive(NewIssuePayload payload);", receiver);
        Assert.Contains("<see cref=\"NewIssuePayload\"/>", receiver);
    }

    [Fact]
    public void Load_ReadsOneCallbackIntoItsExpressionAndPayload()
    {
        var spec = Load(DeclaredCallback);
        var callback = Assert.Single(Assert.Single(spec.Operations).Callbacks);

        Assert.Equal("onEvent", callback.Name);
        Assert.Equal("{$request.body#/callbackUrl}", callback.Expression);
        Assert.Equal("post", callback.Operation.Verb);
        Assert.Equal("{$request.body#/callbackUrl}", callback.Operation.Path);
        Assert.Equal("OnEventPayload", callback.Operation.Body?.Model);
        Assert.Contains(spec.Schemas, schema => schema.Name == "OnEventPayload");
    }

    [Fact]
    public void Emit_NamesTheRouteAndPayloadOfOneCallback()
    {
        var routes = EmitCallbacks(Load(DeclaredCallback));

        Assert.Contains("public static class PostSubscriptionsCallbacks", routes);
        Assert.Contains("public const string OnEvent = \"{$request.body#/callbackUrl}\";", routes);
        Assert.Contains("<see cref=\"OnEventPayload\"/>", routes);
    }

    [Fact]
    public void Emit_TakesTheReturnsTagFromTheSuccessResponseDescription()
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
                        "description": "The <b>matched</b> issues &amp; their <a href=\"https://example.test\">links</a>.",
                        "content": {
                          "application/json": {
                            "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Doc" } }
                          }
                        }
                      }
                    }
                  }
                },
                "/documents/plain": {
                  "get": {
                    "responses": {
                      "200": {
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } } }
                      }
                    }
                  }
                },
                "/documents/{id}": {
                  "delete": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "   " } }
                  }
                }
              },
              "components": {
                "schemas": { "Doc": { "type": "object", "properties": { "id": { "type": "string" } } } }
              }
            }
            """);
        var api = EmitApi(spec);

        // The description is read as prose: the tags go, a link keeps its label and target, and
        // the entity stays escaped so the comment remains valid XML.
        Assert.Contains(
            "/// <returns>The matched issues &amp; their links (https://example.test).</returns>",
            api);

        // A response that writes no description, and one that writes only spaces, keep the fixed
        // sentence for the body and for the void response.
        Assert.Contains(
            "/// <returns>The response body with its status code and headers; a non-success status carries an ApiError in <see cref=\"ApiResponse.Error\"/> instead of throwing.</returns>",
            api);
        Assert.Contains(
            "/// <returns>The status code and headers of the response; a non-success status carries an ApiError in <see cref=\"ApiResponse.Error\"/> instead of throwing.</returns>",
            api);
    }

    [Theory]
    [InlineData("""{ "type": ["integer", "null"] }""")]
    [InlineData("""{ "type": "integer", "nullable": true }""")]
    public void Emit_KeepsARequiredParameterNullableWhenItsSchemaAllowsNull(string schema)
    {
        var client = EmitClient(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "limit", "in": "query", "required": true, "schema": {{schema}} },
                      { "name": "opt", "in": "query", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        Assert.Contains("int? limit,", client);
        Assert.DoesNotContain("int limit", client);
        Assert.Contains(
            """if (limit is not null) queryParameters.Add(new("limit", limit.Value.ToString(CultureInfo.InvariantCulture)));""",
            client);
        Assert.Contains("string? opt = null", client);
    }

    [Fact]
    public void Emit_GuardsARequiredNullableHeaderCookieAndArray()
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
                      { "name": "tags", "in": "query", "required": true, "schema": { "type": ["array", "null"], "items": { "type": "string" } } },
                      { "name": "X-Count", "in": "header", "required": true, "schema": { "type": ["integer", "null"] } },
                      { "name": "session", "in": "cookie", "required": true, "schema": { "type": ["boolean", "null"] } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        Assert.Contains("IReadOnlyList<string>? tags,", client);
        Assert.Contains("int? xCount,", client);
        Assert.Contains("bool? session,", client);
        Assert.Contains(
            """if (tags is not null) foreach (var tagsEntry in tags) queryParameters.Add(new("tags", tagsEntry));""",
            client);
        Assert.Contains(
            """if (xCount is not null) request.Headers.TryAddWithoutValidation("X-Count", xCount.Value.ToString(CultureInfo.InvariantCulture));""",
            client);
        Assert.Contains(
            """if (session is not null) cookies.Add("session=" + (session.Value ? "true" : "false"));""",
            client);
    }

    [Fact]
    public void Emit_SendsTheNameOfAnEmptyAllowedQueryParameterWithNoValue()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "filter", "in": "query", "allowEmptyValue": true, "schema": { "type": "string" } },
                      { "name": "kind", "in": "query", "required": true, "allowEmptyValue": true, "schema": { "type": "string" } },
                      { "name": "q", "in": "query", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        Assert.Contains(
            """if (filter is not null) queryParameters.Add(new("filter", filter));""",
            client);
        Assert.Contains(
            """if (filter is null) queryParameters.Add(new("filter", string.Empty));""",
            client);
        Assert.Contains("string kind,", client);
        Assert.DoesNotContain("if (kind is null)", client);
        Assert.DoesNotContain("if (q is null) queryParameters.Add", client);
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
        Assert.Null(spec.DefaultBaseUrl);
    }

    [Theory]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"urn:foo"}],"paths":{}}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://{host}/api"}],"paths":{}}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://{host}/api/{version}","variables":{"host":{"default":"api.example.com"},"version":{"enum":["v1"]}}}],"paths":{}}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://api.example.com:{port}/v2","variables":{"port":{"default":8080}}}],"paths":{}}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://{host}/api","variables":{"host":{"default":"{base}"}}}],"paths":{}}""")]
    public void Load_LeavesTheBaseUrlUnsetWhenTheServerUrlCannotBeUsed(string json)
    {
        var spec = Load(json);

        Assert.Null(spec.DefaultBaseUrl);
    }

    [Fact]
    public void Load_UsesTheFallbackOnlyWhenTheDocumentSuppliesNone()
    {
        var spec = SpecLoader.Load(
            JsonDocument.Parse(
                """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"paths":{}}"""),
            "https://fallback.example/api/");

        Assert.Equal("https://fallback.example/api/", spec.DefaultBaseUrl);
    }

    [Fact]
    public void Load_ResolvesAProtocolRelativeServerAgainstSelf()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "$self": "https://api.example.com/v1/openapi.json",
              "servers": [{ "url": "//api.example.com/v2" }],
              "paths": {}
            }
            """);

        Assert.Equal("https://api.example.com/v2/", spec.DefaultBaseUrl);
    }

    [Theory]
    [InlineData("https://api.example.com/v2?x=1", "https://api.example.com/v2/")]
    [InlineData("https://api.example.com/v2#top", "https://api.example.com/v2/")]
    [InlineData("https://api.example.com/v2?x=1#top", "https://api.example.com/v2/")]
    [InlineData("https://api.example.com?x=1", "https://api.example.com/")]
    [InlineData("https://api.example.com/v2/?x=1", "https://api.example.com/v2/")]
    public void Load_PutsTheTrailingSlashOnThePathOfAServerUrlWithAQueryOrFragment(
        string url,
        string expected)
    {
        var spec = Load(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "{{url}}" }],
              "paths": {}
            }
            """);

        Assert.Equal(expected, spec.DefaultBaseUrl);
    }

    [Fact]
    public void Load_PutsTheTrailingSlashOnThePathOfAResolvedServerUrlWithAQuery()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "$self": "https://api.example.com/v1/openapi.json",
              "servers": [{ "url": "/v2?x=1" }],
              "paths": {}
            }
            """);

        Assert.Equal("https://api.example.com/v2/", spec.DefaultBaseUrl);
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

    [Fact]
    public void Emit_WritesNoAllowedValuesForAnEmptyEnum()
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
                    "properties": { "level": { "type": "string", "enum": [] } }
                  }
                }
              }
            }
            """,
            "Document");

        Assert.DoesNotContain("Allowed values", model);
    }

    [Fact]
    public void Load_TwoReadsOfOneDocumentAreEqual()
    {
        const string json =
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Pets", "version": "1" },
              "security": [{ "token": [] }],
              "components": {
                "securitySchemes": { "token": { "type": "http", "scheme": "bearer" } },
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "required": ["kind"],
                    "discriminator": { "propertyName": "kind", "mapping": { "cat": "#/components/schemas/Cat" } },
                    "properties": {
                      "kind": { "type": "string" },
                      "tag": { "$ref": "#/components/schemas/Pet/$defs/Tag" }
                    },
                    "$defs": { "Tag": { "type": "object", "properties": { "label": { "type": "string" } } } }
                  },
                  "Cat": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Pet" },
                      { "type": "object", "properties": { "whiskers": { "type": "integer" } } }
                    ]
                  }
                }
              },
              "paths": {
                "/pets/{id}": {
                  "get": {
                    "tags": ["Pets"],
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } },
                      { "name": "limit", "in": "query", "schema": { "type": "integer", "default": 10 } },
                      { "name": "X-Trace", "in": "header", "schema": { "type": "string" } }
                    ],
                    "responses": {
                      "200": {
                        "description": "one",
                        "headers": { "ETag": { "schema": { "type": "string" } } },
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Pet" } } }
                      }
                    }
                  }
                }
              }
            }
            """;

        var first = Load(json);
        var second = Load(json);

        Assert.NotSame(first, second);
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal(first.Schemas, second.Schemas);
        Assert.Equal(first.Operations, second.Operations);
    }

    /// <summary>
    /// A security scheme keeps the details the document states about it — an OAuth 2.0 flow's
    /// endpoints and scopes, a bearer format, an OpenID Connect discovery document and 3.2's
    /// deprecation — so the generated tree can say how a credential is obtained.
    /// </summary>
    [Fact]
    public void Load_ReadsASecuritySchemesOwnDetails()
    {
        const string json =
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Acme", "version": "1" },
              "security": [{ "oauth": ["read:documents"] }, { "oidc": [] }, { "legacy": [] }],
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
                      "clientCredentials": {
                        "tokenUrl": "https://auth.example.test/token",
                        "scopes": {}
                      },
                      "deviceAuthorization": {
                        "deviceAuthorizationUrl": "https://auth.example.test/device",
                        "tokenUrl": "https://auth.example.test/token",
                        "scopes": { "read:documents": "Read the documents." }
                      }
                    }
                  },
                  "oidc": {
                    "type": "openIdConnect",
                    "openIdConnectUrl": "https://auth.example.test/.well-known/openid-configuration"
                  },
                  "legacy": {
                    "type": "http",
                    "scheme": "bearer",
                    "bearerFormat": "JWT",
                    "deprecated": true
                  }
                }
              },
              "paths": {}
            }
            """;

        var first = Load(json);
        var second = Load(json);

        Assert.NotSame(first, second);
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());

        var oauth = first.SecuritySchemes["oauth"];
        Assert.Equal(
            ["authorizationCode", "clientCredentials", "deviceAuthorization"],
            oauth.Flows.Select(static flow => flow.Name));

        var code = oauth.Flows[0];
        Assert.Equal("https://auth.example.test/authorize", code.AuthorizationUrl);
        Assert.Equal("https://auth.example.test/token", code.TokenUrl);
        Assert.Equal("https://auth.example.test/refresh", code.RefreshUrl);

        var scope = Assert.Single(code.Scopes);
        Assert.Equal("read:documents", scope.Name);
        Assert.Equal("Read the documents.", scope.Description);

        // 3.2's device flow is read under the name the document writes, with its own endpoint.
        var device = oauth.Flows[2];
        Assert.Equal("https://auth.example.test/device", device.DeviceAuthorizationUrl);

        Assert.Equal(
            "https://auth.example.test/.well-known/openid-configuration",
            first.SecuritySchemes["oidc"].OpenIdConnectUrl);
        Assert.Equal("JWT", first.SecuritySchemes["legacy"].BearerFormat);
        Assert.True(first.SecuritySchemes["legacy"].Deprecated);
    }

    [Fact]
    public void Load_AChangedSchemaMakesTwoReadsDiffer()
    {
        const string json =
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": { "title": { "type": "string" } }
                  }
                }
              }
            }
            """;

        Assert.NotEqual(Load(json), Load(json.Replace(
            "\"properties\": { \"title\": { \"type\": \"string\" } }",
            "\"properties\": { \"title\": { \"type\": \"integer\" } }")));
    }

    /// <summary>The plan an emitter takes, built the way a run builds it.</summary>
    private static DocumentPlan Plan(Spec spec) => DocumentPlan.From(spec);

    /// <summary>The plan an emitter takes, reporting into the log a run shares between its stages.</summary>
    private static DocumentPlan Plan(Spec spec, ISet<string>? untyped) =>
        untyped is null ? DocumentPlan.From(spec) : DocumentPlan.From(spec, untyped);

    private static Spec Load(string json)
    {
        var directory = Scratch();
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

    [Fact]
    public void Load_IgnoresAPathsMemberThatIsNotATemplateOrAnExtension()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/x": {
                  "get": { "responses": { "204": { "description": "d" } } }
                },
                "plain": {
                  "get": { "responses": { "204": { "description": "d" } } }
                },
                "x-internal": {
                  "get": { "responses": { "204": { "description": "d" } } }
                }
              }
            }
            """);

        var operation = Assert.Single(spec.Operations);
        Assert.Equal("/x", operation.Path);
    }

    [Fact]
    public void Load_CarriesTheOperationIdAsWritten()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "operationId": "getIssuesById",
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/bugs": {
                  "get": { "responses": { "204": { "description": "done" } } }
                }
              }
            }
            """);

        Assert.Equal(
            "getIssuesById",
            spec.Operations.Single(operation => operation.Path == "/issues").OperationId);
        Assert.Null(spec.Operations.Single(operation => operation.Path == "/bugs").OperationId);
    }

    [Fact]
    public void Assign_NamesTheMethodFromTheOperationId()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "operationId": "get-issues-by-id",
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/feed": {
                  "get": {
                    "operationId": "fetchIssuesAsync",
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/punctuation": {
                  "get": {
                    "operationId": "***",
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/fallback": {
                  "get": { "responses": { "204": { "description": "done" } } }
                }
              }
            }
            """);

        var names = OperationNaming.Assign(spec.Operations);
        string NameOf(string path) => names[spec.Operations.Single(operation => operation.Path == path)];

        Assert.Equal("GetIssuesByIdAsync", NameOf("/issues"));
        Assert.Equal("FetchIssuesAsync", NameOf("/feed"));
        Assert.Equal("GetPunctuationAsync", NameOf("/punctuation"));
        Assert.Equal("GetFallbackAsync", NameOf("/fallback"));
    }

    [Fact]
    public void Assign_NumbersAnOperationIdTwoOperationsShare()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "operationId": "getIssues",
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/bugs": {
                  "get": {
                    "operationId": "getIssues",
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        var names = OperationNaming.Assign(spec.Operations);

        Assert.Equal(
            ["GetIssuesAsync", "GetIssuesAsync2"],
            names.Values.OrderBy(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public void Emit_NamesTheClientMethodFromTheOperationId()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "operationId": "listIssues",
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        var client = EmitClient(spec);

        Assert.Contains(" ListIssuesAsync(", client);
        Assert.DoesNotContain("GetIssuesAsync(", client);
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

        var untyped = new HashSet<string>(StringComparer.Ordinal);
        var model = EmitModel(spec, "Document", untyped);

        Assert.Contains("public JsonElement? Page { get; init; }", model);
        Assert.Contains("#/components/parameters/Page", untyped);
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
                    "properties": { "extra": { "$ref": "https://other.test/spec.json#/Extra" } }
                  }
                }
              }
            }
            """);

        var untyped = new HashSet<string>(StringComparer.Ordinal);
        Assert.Contains("public JsonElement? Extra { get; init; }", EmitModel(spec, "Document", untyped));
        Assert.Contains("https://other.test/spec.json#/Extra", untyped);
    }

    [Fact]
    public void Emit_MapsAParameterReferenceToJsonElement()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/y": {
                  "get": {
                    "parameters": [
                      { "name": "filter", "in": "query", "schema": { "$ref": "#/components/parameters/Page" } },
                      {
                        "name": "limit",
                        "in": "query",
                        "required": true,
                        "schema": { "$ref": "#/components/parameters/Count" }
                      },
                      { "name": "X-Trace", "in": "header", "schema": { "$ref": "https://other.test/spec.json#/Extra" } },
                      { "name": "session", "in": "cookie", "schema": { "$ref": "#/components/parameters/Page" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "parameters": {
                  "Page": { "name": "page", "in": "query", "schema": { "type": "integer" } },
                  "Count": { "name": "count", "in": "query", "schema": { "type": "integer" } }
                }
              }
            }
            """);

        var untyped = new HashSet<string>(StringComparer.Ordinal);
        var client = EmitClient(spec, untyped);

        Assert.Contains("JsonElement limit,", client);
        Assert.Contains("JsonElement? filter = null", client);
        Assert.Contains("JsonElement? xTrace = null", client);
        Assert.Contains("JsonElement? session = null", client);
        Assert.Contains("queryParameters.Add(new(\"limit\", JsonQueryString(limit)));", client);
        Assert.Contains("if (filter is not null) queryParameters.Add(new(\"filter\", JsonQueryString(filter)));", client);
        Assert.Contains("TryAddWithoutValidation(\"X-Trace\", JsonQueryString(xTrace));", client);
        Assert.Contains("cookies.Add(\"session=\" + JsonQueryString(session));", client);
        Assert.Contains("#/components/parameters/Page", untyped);
        Assert.Contains("https://other.test/spec.json#/Extra", untyped);
    }

    [Fact]
    public void Emit_TypesAParameterFromTheSchemaItReferences()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/y": {
                  "post": {
                    "parameters": [
                      { "name": "flag", "in": "query", "schema": { "$ref": "#/components/schemas/Enabled" } },
                      { "name": "ids", "in": "query", "schema": { "$ref": "#/components/schemas/Ids" } },
                      { "name": "chain", "in": "query", "schema": { "$ref": "#/components/schemas/Chain" } },
                      { "name": "either", "in": "query", "schema": { "$ref": "#/components/schemas/Either" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Enabled": { "type": "boolean" },
                  "Ids": { "type": "array", "items": { "type": "string" } },
                  "Count": { "type": "integer" },
                  "Chain": { "$ref": "#/components/schemas/Count" },
                  "Either": { "type": ["string", "integer"] }
                }
              }
            }
            """);

        var record = EmitParameters(spec);

        Assert.Contains("bool? Flag { get; init; } = null;", record);
        Assert.Contains("IReadOnlyList<string>? Ids { get; init; } = null;", record);
        Assert.Contains("int? Chain { get; init; } = null;", record);
        Assert.Contains("JsonElement? Either { get; init; } = null;", record);
        Assert.Empty(spec.UntypedReferences);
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

        var untyped = new HashSet<string>(StringComparer.Ordinal);
        var model = EmitModel(spec, "Document", untyped);

        Assert.Contains("public partial record Document\n{", model);
        Assert.Contains("#/components/parameters/Page", untyped);
    }

    [Fact]
    public void Emit_ReportsAFurtherAllOfBaseThatIsNotASchema()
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
                  "Base": { "type": "object", "properties": { "id": { "type": "string" } } },
                  "Odd": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Base" },
                      { "$ref": "#/components/parameters/Page" }
                    ]
                  }
                }
              }
            }
            """);

        // The loader reports it, before any emitter runs.
        Assert.Contains("#/components/parameters/Page", spec.UntypedReferences);

        var model = EmitModel(spec, "Odd");

        Assert.Contains("public partial record Odd : Base", model);
        Assert.DoesNotContain("Page", model);
    }

    [Fact]
    public void Emit_ReportsATransitiveBaseThatIsNotASchemaAsItIsWritten()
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
                  "Left": { "type": "object", "properties": { "left": { "type": "string" } } },
                  "Side": {
                    "$ref": "#/components/parameters/Page",
                    "properties": { "side": { "type": "string" } }
                  },
                  "Both": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Left" },
                      { "$ref": "#/components/schemas/Side" }
                    ]
                  }
                }
              }
            }
            """);

        // Both only names Side; Side's own base is what the copy walk reaches, and the reference
        // it reports keeps the pointer it was written with.
        Assert.Contains("#/components/parameters/Page", spec.UntypedReferences);
        Assert.DoesNotContain("Page", spec.UntypedReferences);

        var model = EmitModel(spec, "Both");

        Assert.Contains("public partial record Both : Left", model);
        Assert.Contains("public string? Side { get; init; }", model);
    }

    [Fact]
    public void Emit_JoinsADiscriminatorBaseReachedThroughAFurtherAllOfBase()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Root": {
                    "type": "object",
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "id": { "type": "string" } }
                  },
                  "Mid": {
                    "allOf": [{ "$ref": "#/components/schemas/Root" }],
                    "properties": { "mid": { "type": "string" } }
                  },
                  "Aside": {
                    "type": "object",
                    "properties": { "aside": { "type": "string" } }
                  },
                  "Deep": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Aside" },
                      { "$ref": "#/components/schemas/Mid" }
                    ],
                    "properties": { "own": { "type": "string" } }
                  },
                  "Direct": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Aside" },
                      { "$ref": "#/components/schemas/Root" }
                    ]
                  }
                }
              }
            }
            """);

        var warnings = new List<string>();
        var directory = Scratch();
        try
        {
            var (sources, emitted) = ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default);
            Emitted.Write(sources);
            warnings.AddRange(emitted);

            // The further base is the one that anchors the discriminator, so it becomes the C# base:
            // Deep extends Mid two levels below Root, and both bases name the subtype they gained.
            Assert.True(warnings.Count == 0, string.Join("; ", warnings));

            var root = File.ReadAllText(
                Directory.GetFiles(directory, "Root.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("[JsonPolymorphic(TypeDiscriminatorPropertyName = \"$type\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Mid), \"Mid\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Deep), \"Deep\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Direct), \"Direct\")]", root);

            var mid = File.ReadAllText(
                Directory.GetFiles(directory, "Mid.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("[JsonDerivedType(typeof(Deep), \"Deep\")]", mid);

            var deep = File.ReadAllText(
                Directory.GetFiles(directory, "Deep.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public partial record Deep : Mid", deep);
            Assert.Contains("public string? Aside { get; init; }", deep);
            Assert.Contains("public string? Own { get; init; }", deep);

            var direct = File.ReadAllText(
                Directory.GetFiles(directory, "Direct.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public partial record Direct : Root", direct);
            Assert.Contains("public string? Aside { get; init; }", direct);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_ReportsTheSecondDiscriminatorBaseAClassCannotExtend()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Left": {
                    "type": "object",
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "id": { "type": "string" } }
                  },
                  "Right": {
                    "type": "object",
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "id": { "type": "string" } }
                  },
                  "Sub": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Left" },
                      { "$ref": "#/components/schemas/Right" }
                    ]
                  }
                }
              }
            }
            """);

        var warnings = new List<string>();
        var directory = Scratch();
        try
        {
            var (sources, emitted) = ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default);
            Emitted.Write(sources);
            warnings.AddRange(emitted);

            // Two discriminated bases leave one of them outside the class, and that one is named:
            // the first is the base it extends, so only the second has no subtype for the class.
            Assert.Contains(
                "Sub: further allOf base Right carries a discriminator, but a C# class has one base; "
                + "Right gets no subtype for Sub.",
                warnings);

            var sub = File.ReadAllText(
                Directory.GetFiles(directory, "Sub.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public partial record Sub : Left", sub);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_KeepsSilentWhenTheFurtherBaseBringsNoDiscriminator()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Root": {
                    "type": "object",
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "id": { "type": "string" } }
                  },
                  "Mid": {
                    "allOf": [{ "$ref": "#/components/schemas/Root" }],
                    "properties": { "mid": { "type": "string" } }
                  },
                  "Other": {
                    "type": "object",
                    "properties": { "other": { "type": "string" } }
                  },
                  "Base": {
                    "type": "object",
                    "properties": { "base": { "type": "string" } }
                  },
                  "Plain": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Other" },
                      { "$ref": "#/components/schemas/Base" }
                    ]
                  },
                  "Reached": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Mid" },
                      { "$ref": "#/components/schemas/Root" }
                    ]
                  }
                }
              }
            }
            """);

        var warnings = new List<string>();
        var directory = Scratch();
        try
        {
            var (sources, emitted) = ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default);
            Emitted.Write(sources);
            warnings.AddRange(emitted);

            // Mid is Root's C# base for Reached, so the extra Root base loses nothing; Plain names no
            // discriminator base at all.
            Assert.True(warnings.Count == 0, string.Join("; ", warnings));

            var root = File.ReadAllText(
                Directory.GetFiles(directory, "Root.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("[JsonPolymorphic(TypeDiscriminatorPropertyName = \"$type\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Mid), \"Mid\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Reached), \"Reached\")]", root);
            Assert.DoesNotContain("public string Type", root);

            var reached = File.ReadAllText(
                Directory.GetFiles(directory, "Reached.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("public partial record Reached : Mid", reached);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_NamesTheValueItSubstitutesForADuplicateDiscriminatorValue()
    {
        var spec = LoadPatched(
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

        var warnings = new List<string>();
        var directory = Scratch();
        try
        {
            var (sources, emitted) = ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default);
            Emitted.Write(sources);
            warnings.AddRange(emitted);

            // Both the schema name and its first suffix are already spoken for, so the message names
            // the second suffix the attribute actually carries, and the attribute keeps one value
            // per subtype.
            Assert.Equal(
                new[]
                {
                    "duplicate discriminator value 'pet' under Root; using 'pet_2' instead.",
                    "duplicate discriminator value 'pet_2' under Root; using 'pet_2_2' instead.",
                },
                warnings);

            var root = File.ReadAllText(
                Directory.GetFiles(directory, "Root.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("[JsonDerivedType(typeof(Cat), \"pet\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Pet), \"pet_2\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Pet2), \"pet_2_2\")]", root);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_KeepsTheSchemaNameInADuplicateDiscriminatorValueWarningWhenItIsFree()
    {
        var spec = LoadPatched(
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
                  "Mid": {
                    "allOf": [{ "$ref": "#/components/schemas/Root" }],
                    "discriminator": {
                      "propertyName": "kind",
                      "mapping": { "pet": "#/components/schemas/Dog" }
                    },
                    "properties": { "mid": { "type": "string" } }
                  },
                  "Dog": {
                    "allOf": [{ "$ref": "#/components/schemas/Mid" }],
                    "properties": { "bark": { "type": "string" } }
                  }
                }
              }
            }
            """);

        var warnings = new List<string>();
        var directory = Scratch();
        try
        {
            var (sources, emitted) = ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default);
            Emitted.Write(sources);
            warnings.AddRange(emitted);

            // Dog's schema name is free, so the fallback is the name itself and the message names it.
            Assert.Equal(
                new[] { "duplicate discriminator value 'pet' under Root; using 'Dog' instead." },
                warnings);

            var root = File.ReadAllText(
                Directory.GetFiles(directory, "Root.cs", SearchOption.AllDirectories).Single());
            Assert.Contains("[JsonDerivedType(typeof(Cat), \"pet\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Mid), \"Mid\")]", root);
            Assert.Contains("[JsonDerivedType(typeof(Dog), \"Dog\")]", root);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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
        Assert.Contains("public partial record Multi : Root", model);
        Assert.Contains("public required string Side2 { get; init; }", model);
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

        Assert.Contains("public partial record Part : Base", model);
        Assert.Contains("public string? Extra { get; init; }", model);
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

        Assert.Contains("public partial record Both : Left", model);
        Assert.Contains("public string? Right { get; init; }", model);
        Assert.DoesNotContain("public string? Left { get; init; }", model);
    }

    [Fact]
    public void Emit_TypesARefBesideASiblingAsTheModelItNames()
    {
        var spec = LoadPatched(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/pets": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": {
                          "schema": {
                            "$ref": "#/components/schemas/Pet",
                            "description": "A pet to create"
                          }
                        }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "$ref": "#/components/schemas/Pet",
                              "description": "The pet that was created"
                            }
                          }
                        }
                      }
                    }
                  },
                  "get": {
                    "parameters": [
                      {
                        "name": "limit",
                        "in": "query",
                        "schema": {
                          "$ref": "#/components/schemas/Count",
                          "description": "how many to return"
                        }
                      }
                    ],
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "array",
                              "items": {
                                "$ref": "#/components/schemas/Pet",
                                "description": "one pet"
                              }
                            }
                          }
                        }
                      }
                    }
                  }
                },
                "/pets/clash": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "$ref": "#/components/schemas/Clash",
                              "description": "One pet or another"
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
                  "Pet": {
                    "type": "object",
                    "properties": { "name": { "type": "string" } }
                  },
                  "Count": { "type": "integer" },
                  "Clash": { "oneOf": [ { "$ref": "#/components/schemas/Pet" } ] }
                }
              }
            }
            """);

        var client = EmitClient(spec);

        Assert.Contains("Task<ApiResponse<Contracts.Pet>> PostPetsAsync(", client);
        Assert.Contains("Contracts.Pet body", client);
        Assert.Contains("IReadOnlyList<Contracts.Pet>>> GetPetsAsync(", client);
        Assert.Contains("int? limit = null", client);

        // A union with no base to be typed as is the document's own union type, so a sibling beside
        // its reference still resolves to that type rather than to raw JSON.
        Assert.Contains("Task<ApiResponse<Contracts.UnionValue>> GetPetsClashAsync(", client);
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_TypesUnionBodiesAndResponsesAsTheDiscriminatedBase()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {
                "/pets": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": {
                          "schema": {
                            "oneOf": [
                              { "$ref": "#/components/schemas/Cat" },
                              { "$ref": "#/components/schemas/Dog" }
                            ]
                          }
                        }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "anyOf": [
                                { "$ref": "#/components/schemas/Cat" },
                                { "$ref": "#/components/schemas/Dog" }
                              ]
                            }
                          }
                        }
                      }
                    }
                  }
                },
                "/pets/all": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "array",
                              "items": {
                                "oneOf": [
                                  { "$ref": "#/components/schemas/Cat" },
                                  { "$ref": "#/components/schemas/Dog" }
                                ]
                              }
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
                  "Animal": {
                    "type": "object",
                    "discriminator": { "propertyName": "kind" },
                    "required": ["kind"],
                    "properties": { "kind": { "type": "string" } }
                  },
                  "Cat": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Animal" },
                      { "type": "object", "properties": { "chases": { "type": "boolean" } } }
                    ]
                  },
                  "Dog": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Animal" },
                      { "type": "object", "properties": { "barks": { "type": "boolean" } } }
                    ]
                  }
                }
              }
            }
            """);

        Assert.Contains("Task<ApiResponse<Contracts.Animal>> PostPetsAsync(", client);
        Assert.Contains("Contracts.Animal body", client);
        Assert.Contains("Task<ApiResponse<IReadOnlyList<Contracts.Animal>>> GetPetsAllAsync(", client);
    }

    [Fact]
    public void Emit_NamesAnInlineBodyAndResponseAsModels()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Things", "version": "1" },
              "paths": {
                "/things": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "object",
                              "properties": {
                                "id": { "type": "integer" },
                                "label": { "type": "string", "readOnly": true }
                              },
                              "required": ["id"]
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
                          "schema": {
                            "type": "object",
                            "properties": {
                              "name": { "type": "string" },
                              "count": { "type": "integer" }
                            },
                            "required": ["name"]
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "no content" } }
                  }
                }
              }
            }
            """);

        Assert.Equal(2, spec.Schemas.Count);
        Assert.True(spec.ByName["PostThingsRequest"].Properties
            .Single(property => property.JsonName == "name").Required);
        Assert.True(spec.ByName["GetThingsResponse"].Properties
            .Single(property => property.JsonName == "label").ReadOnly);

        var client = EmitClient(spec);
        Assert.Contains("Task<ApiResponse<Contracts.GetThingsResponse>> GetThingsAsync(", client);
        Assert.Contains("Contracts.PostThingsRequest body", client);

        var body = EmitModel(spec, "PostThingsRequest");
        Assert.Contains("public required string Name { get; init; }", body);
        Assert.Contains("public int? Count { get; init; }", body);
        Assert.Contains("public required int Id { get; init; }", EmitModel(spec, "GetThingsResponse"));
    }

    [Fact]
    public void Emit_KeepsTheSchemaNameOfABodyThatNamesOne()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Things", "version": "1" },
              "paths": {
                "/things": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": {
                          "schema": { "$ref": "#/components/schemas/NewThing" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "no content" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "NewThing": {
                    "type": "object",
                    "properties": { "name": { "type": "string" } }
                  }
                }
              }
            }
            """);

        Assert.Equal("NewThing", Assert.Single(spec.Schemas).Name);
        Assert.False(spec.ByName.ContainsKey("PostThingsRequest"));
        Assert.Contains("Contracts.NewThing body", EmitApi(spec, "Things"));
    }

    [Fact]
    public void Emit_TypesAFreeFormBodyAsAMapAndAnInlineArrayItemAsAModel()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Things", "version": "1" },
              "paths": {
                "/loose": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": { "schema": { "type": "object" } }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "array",
                              "items": {
                                "type": "object",
                                "properties": { "id": { "type": "integer" } }
                              }
                            }
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
            """);

        // A free-form object is a map whose keys the document never names, and an array names the
        // model its elements are written as.
        Assert.Contains("Task<ApiResponse<IReadOnlyList<Contracts.PostLooseResponseItem>>> PostLooseAsync(", client);
        Assert.Contains("Dictionary<string, JsonElement> body", client);
    }

    [Fact]
    public void Emit_NamesAnInlineObjectAtEveryPositionBelowABodyOrResponseRoot()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Inline", "version": "1" },
              "paths": {
                "/allof": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": {
                          "schema": { "allOf": [ { "type": "object", "properties": { "code": { "type": "string" } } } ] }
                        }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "allOf": [ { "type": "object", "properties": { "code": { "type": "string" } } } ] }
                          }
                        }
                      }
                    }
                  }
                },
                "/form": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/x-www-form-urlencoded": {
                          "schema": { "type": "object", "properties": { "name": { "type": "string" } } }
                        }
                      }
                    },
                    "responses": { "204": { "description": "no content" } }
                  }
                },
                "/union": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "oneOf": [
                                { "type": "object", "properties": { "id": { "type": "integer" } } },
                                { "type": "string" }
                              ]
                            }
                          }
                        }
                      }
                    }
                  }
                },
                "/composed-base": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": { "schema": { "allOf": [ { "$ref": "#/components/schemas/Base" } ] } }
                      }
                    },
                    "responses": { "204": { "description": "no content" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Base": { "type": "object", "properties": { "id": { "type": "integer" } } },
                  "Doc": {
                    "type": "object",
                    "properties": {
                      "plain": { "type": "object", "properties": { "a": { "type": "string" } } },
                      "items": {
                        "type": "array",
                        "items": { "type": "object", "properties": { "b": { "type": "string" } } }
                      },
                      "composed": { "allOf": [ { "type": "object", "properties": { "c": { "type": "string" } } } ] },
                      "union": {
                        "oneOf": [
                          { "type": "object", "properties": { "d": { "type": "string" } } },
                          { "type": "string" }
                        ]
                      }
                    }
                  }
                }
              }
            }
            """);

        Assert.Equal(7, spec.Schemas.Count);
        Assert.Empty(spec.UntypedReferences);

        var doc = EmitModel(spec, "Doc");
        Assert.Contains("public DocPlain? Plain { get; init; }", doc);
        Assert.Contains("public List<DocItemsItem>? Items { get; init; }", doc);
        Assert.Contains("public DocComposed? Composed { get; init; }", doc);
        Assert.Contains("public UnionValue? Union { get; init; }", doc);

        // A property, an items element and an allOf part each name a model of their own, so an
        // inline object is a class however deep the document writes it; only a union of inline
        // schemas has no base to be typed as, so it is carried by the document's union type.
        Assert.Contains("Contracts.PostAllofRequest body", EmitApi(spec, "Allof"));
        Assert.Contains("Task<ApiResponse<Contracts.PostAllofResponse>> PostAllofAsync(", EmitApi(spec, "Allof"));
        Assert.Contains("JsonElement body", EmitApi(spec, "Form"));
        Assert.Contains("Task<ApiResponse<Contracts.UnionValue>> GetUnionAsync(", EmitApi(spec, "Union"));

        // An allOf whose part names a component is that component, so its base is kept.
        Assert.Contains("Contracts.Base body", EmitApi(spec, "ComposedBase"));
    }

    [Fact]
    public void Emit_NamesAnInlineModelByTheClassItWrites()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Digit", "version": "1" },
              "paths": {
                "/things/{id}/0": {
                  "put": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": {
                          "schema": { "type": "object", "properties": { "name": { "type": "string" } } }
                        }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "type": "object", "properties": { "code": { "type": "string" } } }
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
            """);

        // The method keeps the underscore so a digit cannot start its name, while the class drops it:
        // the signature has to spell the type the model emitter writes, or the tree does not compile.
        var api = EmitApi(spec, "Things");
        Assert.Contains("Contracts.PutThingsById0Request body", api);
        Assert.Contains("Task<ApiResponse<Contracts.PutThingsById0Response>> PutThingsById_0Async(", api);
    }

    [Fact]
    public void Emit_SuffixesAnInlineModelWhoseNameIsTaken()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Things", "version": "1" },
              "paths": {
                "/things": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "object",
                              "properties": { "id": { "type": "integer" } }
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
                  "GetThingsResponse": {
                    "type": "object",
                    "properties": { "taken": { "type": "boolean" } }
                  }
                }
              }
            }
            """);

        Assert.Contains("Task<ApiResponse<Contracts.GetThingsResponse2>> GetThingsAsync(", EmitClient(spec));
        Assert.Contains("public int? Id { get; init; }", EmitModel(spec, "GetThingsResponse2"));
    }

    [Fact]
    public void Emit_NamesAComponentByTheTitleItWrites()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Billing", "version": "1" },
              "paths": {
                "/accounts/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "$ref": "#/components/schemas/v2.core.account" }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "v2.core.account": {
                    "title": "Account",
                    "type": "object",
                    "properties": {
                      "email": { "type": "string" },
                      "owner": { "$ref": "#/components/schemas/v2.core.account_person" }
                    }
                  },
                  "v2.core.account_person": {
                    "type": "object",
                    "properties": { "name": { "type": "string" } }
                  }
                }
              }
            }
            """);

        // The title names the class the component is written as, while the registered name stays the
        // key every reference, base and discriminator resolves through.
        Assert.Equal("Account", spec.TypeNameOf("v2.core.account"));
        Assert.Equal("V2CoreAccountPerson", spec.TypeNameOf("v2.core.account_person"));
        Assert.Contains("public partial record Account\n", EmitModel(spec, "v2.core.account"));
        Assert.Contains("public V2CoreAccountPerson? Owner { get; init; }", EmitModel(spec, "v2.core.account"));
        Assert.Contains("Task<ApiResponse<Contracts.Account>> GetAccountsByIdAsync(", EmitClient(spec));
    }

    [Fact]
    public void Emit_RepairsATitleThatIsNotAnIdentifier()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Reading", "version": "1" },
              "paths": {
                "/things": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "$ref": "#/components/schemas/Thing" }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Thing": {
                    "title": "read:thing",
                    "type": "object",
                    "properties": { "id": { "type": "integer" } }
                  }
                }
              }
            }
            """);

        // A title is repaired the way any other name is, so one carrying punctuation still names a
        // compilable type, and the registered name it replaces is nowhere in the written C#.
        Assert.Equal("ReadThing", spec.TypeNameOf("Thing"));
        Assert.Contains("public partial record ReadThing\n", EmitModel(spec, "Thing"));
        Assert.Contains("Task<ApiResponse<Contracts.ReadThing>> GetThingsAsync(", EmitClient(spec));
    }

    [Fact]
    public void Emit_NamesAnInlineModelByItsTitle()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Things", "version": "1" },
              "paths": {
                "/things": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "title": "Reading",
                              "type": "object",
                              "properties": { "id": { "type": "integer" } }
                            }
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
            """);

        // A model written in place carries its own title as well, so the class the response reads is
        // the one the document named rather than the one the operation would have synthesized.
        Assert.Equal("Reading", spec.TypeNameOf("GetThingsResponse"));
        Assert.Contains("public partial record Reading\n", EmitModel(spec, "GetThingsResponse"));
        Assert.Contains("Task<ApiResponse<Contracts.Reading>> GetThingsAsync(", EmitClient(spec));
    }

    [Fact]
    public void Emit_NumbersATitleAnotherModelHolds()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Billing", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Account": {
                    "type": "object",
                    "properties": { "id": { "type": "integer" } }
                  },
                  "billing_account": {
                    "title": "Account",
                    "type": "object",
                    "properties": { "email": { "type": "string" } }
                  }
                }
              }
            }
            """);

        // Two schemas cannot name one class, so a title another model already holds is numbered the
        // way a repeated name is.
        Assert.Equal("Account", spec.TypeNameOf("Account"));
        Assert.Equal("Account2", spec.TypeNameOf("billing_account"));
        Assert.Contains("public partial record Account2\n", EmitModel(spec, "billing_account"));
    }

    [Fact]
    public void Emit_ReadsADefsMemberAsAModel()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": {
                      "tag": { "$ref": "#/components/schemas/Pet/$defs/Tag" }
                    },
                    "$defs": {
                      "Tag": {
                        "type": "object",
                        "properties": { "label": { "type": "string" } }
                      }
                    }
                  }
                }
              }
            }
            """);

        Assert.Equal(2, spec.Schemas.Count);
        Assert.Same(spec.ByName["PetTag"], spec.SchemaOf("#/components/schemas/Pet/$defs/Tag"));
        Assert.Equal("PetTag", Plan(spec).TypeNameOf("#/components/schemas/Pet/$defs/Tag"));
        Assert.Contains("public PetTag? Tag { get; init; }", EmitModel(spec, "Pet"));
        Assert.Contains("public string? Label { get; init; }", EmitModel(spec, "PetTag"));
    }

    [Fact]
    public void Emit_ResolvesAnAnchorReference()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": {
                      "tag": { "$ref": "#tag" }
                    },
                    "$defs": {
                      "Tag": {
                        "$anchor": "tag",
                        "type": "object",
                        "properties": { "label": { "type": "string" } }
                      }
                    }
                  }
                }
              }
            }
            """);

        // An anchor names the schema that declares it, so a reference written that way is typed as
        // the class the schema became, exactly as the pointer spelling is.
        Assert.Same(spec.ByName["PetTag"], spec.SchemaOf("#tag"));
        Assert.Equal("PetTag", Plan(spec).TypeNameOf("#tag"));
        Assert.Contains("public PetTag? Tag { get; init; }", EmitModel(spec, "Pet"));
        Assert.Contains("public string? Label { get; init; }", EmitModel(spec, "PetTag"));
    }

    [Fact]
    public void Emit_ResolvesAnIdRelativeReference()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": {
                      "tag": { "$ref": "tag" },
                      "label": { "$ref": "tag#/properties/label" }
                    }
                  },
                  "Tag": {
                    "$id": "tag",
                    "type": "object",
                    "properties": {
                      "label": {
                        "type": "object",
                        "properties": { "value": { "type": "string" } }
                      }
                    }
                  }
                }
              }
            }
            """);

        // A URI a subschema declares as its $id names that subschema, and a pointer after it names
        // a position inside its scope, the way the same pointer written from the document root does.
        Assert.Same(spec.ByName["Tag"], spec.SchemaOf("tag"));
        Assert.Same(spec.ByName["TagLabel"], spec.SchemaOf("tag#/properties/label"));
        Assert.Equal("Tag", Plan(spec).TypeNameOf("tag"));
        Assert.Equal("TagLabel", Plan(spec).TypeNameOf("tag#/properties/label"));
        var pet = EmitModel(spec, "Pet");
        Assert.Contains("public Tag? Tag { get; init; }", pet);
        Assert.Contains("public TagLabel? Label { get; init; }", pet);
        Assert.Contains("public string? Value { get; init; }", EmitModel(spec, "TagLabel"));
    }

    [Fact]
    public void Emit_TypesABase64StringAsBytes()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Files", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Attachment": {
                    "type": "object",
                    "properties": {
                      "content": { "type": "string", "contentEncoding": "base64" },
                      "label": { "type": "string" }
                    }
                  }
                }
              }
            }
            """);

        // A base64 string is the bytes it encodes, so the member carries them rather than the text
        // the document spells; the plain string beside it stays a string.
        var attachment = EmitModel(spec, "Attachment");
        Assert.Contains("public byte[]? Content { get; init; }", attachment);
        Assert.Contains("public string? Label { get; init; }", attachment);
    }

    [Fact]
    public void Emit_TypesABinaryContentTypeAsStream()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Files", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Blob": {
                    "type": "object",
                    "properties": {
                      "data": { "type": "string", "contentMediaType": "application/octet-stream" },
                      "image": { "type": "string", "contentMediaType": "image/png" },
                      "note": { "type": "string", "contentMediaType": "text/plain" }
                    }
                  }
                }
              }
            }
            """);

        // A string that says its content is bytes carries a stream, whether the type is the opaque
        // octet-stream or a format of its own; text content stays the string it is spelled as.
        var blob = EmitModel(spec, "Blob");
        Assert.Contains("public Stream? Data { get; init; }", blob);
        Assert.Contains("public Stream? Image { get; init; }", blob);
        Assert.Contains("public string? Note { get; init; }", blob);
    }

    [Fact]
    public void Emit_SuffixesADefsModelWhoseNameIsTaken()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "PetTag": {
                    "type": "object",
                    "properties": { "code": { "type": "string" } }
                  },
                  "Pet": {
                    "type": "object",
                    "properties": {
                      "tag": { "$ref": "#/components/schemas/Pet/$defs/Tag" }
                    },
                    "$defs": {
                      "Tag": {
                        "type": "object",
                        "properties": { "label": { "type": "string" } }
                      }
                    }
                  }
                }
              }
            }
            """);

        // The component keeps its name and the $defs member takes the suffix, the way an inline
        // model beside a component does.
        Assert.Contains("public PetTag2? Tag { get; init; }", EmitModel(spec, "Pet"));
        Assert.Contains("public string? Code { get; init; }", EmitModel(spec, "PetTag"));
        Assert.Contains("public string? Label { get; init; }", EmitModel(spec, "PetTag2"));
    }

    [Fact]
    public void Emit_ReadsADefsBelowAPropertyOfASchema()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Docs", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Doc": {
                    "type": "object",
                    "properties": {
                      "tag": {
                        "type": "object",
                        "properties": { "x": { "type": "string" } },
                        "$defs": {
                          "Leaf": {
                            "type": "object",
                            "properties": { "deep": { "type": "string" } }
                          }
                        }
                      },
                      "leaf": { "$ref": "#/components/schemas/Doc/properties/tag/$defs/Leaf" }
                    }
                  }
                }
              }
            }
            """);

        // The container is read where the document writes it: an inline object becomes a model of its
        // own, so the property it holds has an owning name to extend and the pointer resolves.
        Assert.Equal(3, spec.Schemas.Count);
        Assert.Same(spec.ByName["DocTag"], spec.SchemaOf("#/components/schemas/Doc/properties/tag"));
        Assert.Same(
            spec.ByName["DocTagLeaf"],
            spec.SchemaOf("#/components/schemas/Doc/properties/tag/$defs/Leaf"));
        var doc = EmitModel(spec, "Doc");
        Assert.Contains("public DocTag? Tag { get; init; }", doc);
        Assert.Contains("public DocTagLeaf? Leaf { get; init; }", doc);
        Assert.Contains("public string? Deep { get; init; }", EmitModel(spec, "DocTagLeaf"));
    }

    [Fact]
    public void Emit_ReadsADefsAtEveryPositionTheDocumentWrites()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Docs", "version": "1" },
              "paths": {
                "/inline": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json": {
                          "schema": {
                            "type": "object",
                            "properties": {
                              "own": { "$ref": "#/paths/~1inline/post/requestBody/content/application~1json/schema/$defs/Own" }
                            },
                            "$defs": {
                              "Own": { "type": "object", "properties": { "a": { "type": "string" } } }
                            }
                          }
                        }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": {
                              "type": "object",
                              "properties": {
                                "nested": {
                                  "type": "object",
                                  "properties": {
                                    "free": { "$ref": "#/paths/~1inline/post/responses/200/content/application~1json/schema/properties/nested/$defs/Leaf" }
                                  },
                                  "$defs": {
                                    "Leaf": { "type": "object", "properties": { "l": { "type": "string" } } }
                                  }
                                },
                                "listed": {
                                  "type": "array",
                                  "items": {
                                    "type": "object",
                                    "properties": {
                                      "deep": { "$ref": "#/paths/~1inline/post/responses/200/content/application~1json/schema/properties/listed/items/$defs/Deep" }
                                    },
                                    "$defs": {
                                      "Deep": { "type": "object", "properties": { "e": { "type": "string" } } }
                                    }
                                  }
                                },
                                "composed": {
                                  "allOf": [
                                    {
                                      "type": "object",
                                      "properties": {
                                        "part": { "$ref": "#/paths/~1inline/post/responses/200/content/application~1json/schema/properties/composed/allOf/0/$defs/Part" }
                                      },
                                      "$defs": {
                                        "Part": { "type": "object", "properties": { "p": { "type": "string" } } }
                                      }
                                    }
                                  ]
                                }
                              },
                              "$defs": {
                                "Own": { "type": "object", "properties": { "b": { "type": "integer" } } }
                              }
                            }
                          }
                        }
                      }
                    }
                  }
                },
                "/root": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "$ref": "#/$defs/Thing" }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "$defs": {
                "Thing": { "type": "object", "properties": { "t": { "type": "string" } } }
              },
              "components": {
                "schemas": {
                  "Nest": {
                    "type": "object",
                    "properties": {
                      "o": { "$ref": "#/components/schemas/Nest/$defs/Outer" },
                      "i": { "$ref": "#/components/schemas/Nest/$defs/Outer/$defs/Inner" }
                    },
                    "$defs": {
                      "Outer": {
                        "type": "object",
                        "properties": { "n": { "type": "string" } },
                        "$defs": {
                          "Inner": { "type": "object", "properties": { "m": { "type": "string" } } }
                        }
                      }
                    }
                  }
                }
              }
            }
            """);

        // Every container the document writes is read where it is written, so a pointer into one
        // names a model and the property that reaches it is typed as that class.
        Assert.Equal(14, spec.Schemas.Count);
        Assert.NotNull(spec.SchemaOf("#/paths/~1inline/post/requestBody/content/application~1json/schema/$defs/Own"));
        Assert.NotNull(spec.SchemaOf("#/paths/~1inline/post/responses/200/content/application~1json/schema/properties/nested/$defs/Leaf"));
        Assert.NotNull(spec.SchemaOf("#/paths/~1inline/post/responses/200/content/application~1json/schema/properties/listed/items/$defs/Deep"));
        Assert.NotNull(spec.SchemaOf("#/paths/~1inline/post/responses/200/content/application~1json/schema/properties/composed/allOf/0/$defs/Part"));
        Assert.NotNull(spec.SchemaOf("#/$defs/Thing"));

        // A member's own $defs is still walked, so the boundary is depth, not the root.
        Assert.Contains("public NestOuter? O { get; init; }", EmitModel(spec, "Nest"));
        Assert.Contains("public NestOuterInner? I { get; init; }", EmitModel(spec, "Nest"));

        Assert.Contains("public PostInlineRequestOwn? Own { get; init; }", EmitModel(spec, "PostInlineRequest"));

        var response = EmitModel(spec, "PostInlineResponse");
        Assert.Contains("public PostInlineResponseNested? Nested { get; init; }", response);
        Assert.Contains("public List<PostInlineResponseListedItem>? Listed { get; init; }", response);
        Assert.Contains("public PostInlineResponseComposed? Composed { get; init; }", response);
        Assert.Contains(
            "public PostInlineResponseNestedLeaf? Free { get; init; }",
            EmitModel(spec, "PostInlineResponseNested"));
        Assert.Contains(
            "public PostInlineResponseListedItemDeep? Deep { get; init; }",
            EmitModel(spec, "PostInlineResponseListedItem"));
        Assert.Contains(
            "public PostInlineResponseComposedPart? Part { get; init; }",
            EmitModel(spec, "PostInlineResponseComposed"));
        Assert.Contains("public string? T { get; init; }", EmitModel(spec, "Thing"));

        // Two path groups, so the surface is read per group rather than from one client file.
        Assert.Contains(
            "Task<ApiResponse<Contracts.PostInlineResponse>> PostInlineAsync(",
            EmitApi(spec, "Inline"));
        Assert.Contains("Task<ApiResponse<Contracts.Thing>> GetRootAsync(", EmitApi(spec, "Root"));
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_ReadsADefsBesideAReferencedBodyAndResponseOnce()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Shared", "version": "1" },
              "paths": {
                "/one": {
                  "post": {
                    "requestBody": { "$ref": "#/components/requestBodies/Form" },
                    "responses": { "200": { "$ref": "#/components/responses/Ok" } }
                  }
                },
                "/two": {
                  "post": {
                    "requestBody": { "$ref": "#/components/requestBodies/Form" },
                    "responses": { "200": { "$ref": "#/components/responses/Ok" } }
                  }
                }
              },
              "components": {
                "requestBodies": {
                  "Form": {
                    "required": true,
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "object",
                          "properties": {
                            "own": { "$ref": "#/components/requestBodies/Form/content/application~1json/schema/$defs/Own" }
                          },
                          "$defs": { "Own": { "type": "object", "properties": { "a": { "type": "string" } } } }
                        }
                      }
                    }
                  }
                },
                "responses": {
                  "Ok": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "object",
                          "properties": {
                            "own": { "$ref": "#/components/responses/Ok/content/application~1json/schema/$defs/Own" }
                          },
                          "$defs": { "Own": { "type": "object", "properties": { "b": { "type": "integer" } } } }
                        }
                      }
                    }
                  }
                }
              }
            }
            """);

        // A body or a response reached by $ref is registered where the component writes it, so
        // the pointer its own $defs is reached by resolves; the second operation naming the same
        // node reuses the model rather than writing a twin under its own method name.
        Assert.Equal(4, spec.Schemas.Count);
        Assert.NotNull(spec.SchemaOf("#/components/requestBodies/Form/content/application~1json/schema/$defs/Own"));
        Assert.NotNull(spec.SchemaOf("#/components/responses/Ok/content/application~1json/schema/$defs/Own"));
        Assert.Contains("public PostOneRequestOwn? Own { get; init; }", EmitModel(spec, "PostOneRequest"));
        Assert.Contains("public PostOneResponseOwn? Own { get; init; }", EmitModel(spec, "PostOneResponse"));
        Assert.Contains("Contracts.PostOneRequest body", EmitApi(spec, "One"));
        Assert.Contains("Contracts.PostOneRequest body", EmitApi(spec, "Two"));
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_TypesASubtypeAndADiscriminatorMappingOfADefsMember()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Shapes", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Shape": {
                    "type": "object",
                    "discriminator": {
                      "propertyName": "kind",
                      "mapping": { "circle": "#/components/schemas/Shape/$defs/Circle" }
                    },
                    "required": ["kind"],
                    "properties": { "kind": { "type": "string" } },
                    "$defs": {
                      "Circle": {
                        "allOf": [
                          { "$ref": "#/components/schemas/Shape" },
                          {
                            "type": "object",
                            "properties": { "radius": { "type": "number" } }
                          }
                        ]
                      }
                    }
                  },
                  "Derived": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Shape/$defs/Circle" },
                      { "type": "object", "properties": { "label": { "type": "string" } } }
                    ]
                  }
                }
              }
            }
            """);

        Assert.Contains(
            "typeof(ShapeCircle), \"circle\"",
            EmitModel(spec, "Shape"));

        var derived = EmitModel(spec, "Derived");
        Assert.Contains("public partial record Derived : ShapeCircle", derived);
        Assert.Contains("public string? Label { get; init; }", derived);

        // The base chain runs through the $defs model, so the properties it and its own base
        // declare are inherited rather than written twice.
        Assert.DoesNotContain("Radius", derived);
        Assert.DoesNotContain("Kind", derived);
    }

    [Fact]
    public void Emit_KeepsAnExternalBaseOutOfTheHierarchy()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "discriminator": { "propertyName": "kind" },
                    "properties": { "kind": { "type": "string" } }
                  },
                  "Cat": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Pet" },
                      { "type": "object", "properties": { "whiskers": { "type": "integer" } } }
                    ]
                  },
                  "Dog": {
                    "allOf": [
                      { "$ref": "https://other.test/spec.yaml#/components/schemas/Pet" },
                      {
                        "type": "object",
                        "properties": { "name": { "type": "string" }, "bark": { "type": "string" } }
                      }
                    ]
                  }
                }
              }
            }
            """);

        // The reference's tail is a component name here, but the class it names is in another
        // document: the model joins no hierarchy and keeps the property it declares.
        var untyped = new HashSet<string>(StringComparer.Ordinal);
        var pet = EmitModel(spec, "Pet", untyped);
        Assert.Contains("typeof(Cat)", pet);
        Assert.DoesNotContain("typeof(Dog)", pet);

        var dog = EmitModel(spec, "Dog", untyped);
        Assert.Contains("public partial record Dog", dog);
        Assert.DoesNotContain("class Dog : Pet", dog);
        Assert.Contains("public string? Name { get; init; }", dog);
        Assert.Contains("https://other.test/spec.yaml#/components/schemas/Pet", untyped);
    }

    [Fact]
    public void Emit_KeepsALocalSubtypeValueWhenAMappingNamesAnotherDocument()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "discriminator": {
                      "propertyName": "kind",
                      "mapping": {
                        "cat": "#/components/schemas/Cat",
                        "feathers": "https://other.test/spec.yaml#/components/schemas/Bird"
                      }
                    },
                    "properties": { "kind": { "type": "string" } }
                  },
                  "Cat": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Pet" },
                      { "type": "object", "properties": { "whiskers": { "type": "integer" } } }
                    ]
                  },
                  "Bird": {
                    "allOf": [
                      { "$ref": "#/components/schemas/Pet" },
                      { "type": "object", "properties": { "wing": { "type": "number" } } }
                    ]
                  }
                }
              }
            }
            """);

        // "feathers" belongs to another document's Bird, so the local Bird keeps the value its
        // name gives it instead of being relabelled.
        Assert.Equal(
            "https://other.test/spec.yaml#/components/schemas/Bird",
            spec.ByName["Pet"].DiscriminatorMapping["feathers"]);

        var pet = EmitModel(spec, "Pet");
        Assert.Contains("typeof(Bird), \"Bird\"", pet);
        Assert.DoesNotContain("feathers", pet);
    }

    [Fact]
    public void Load_ServesARemoteDocumentOnceToEveryReferenceIntoIt()
    {
        var reads = new Dictionary<string, int>(StringComparer.Ordinal);
        var spec = LoadRemote(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {
                "/pets": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/schemas/Kitten" } }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Animal": {
                    "type": "object",
                    "discriminator": {
                      "propertyName": "kind",
                      "mapping": { "dog": "https://schemas.test/pets.json#/components/schemas/Dog" }
                    },
                    "properties": { "kind": { "type": "string" } }
                  },
                  "Kitten": {
                    "allOf": [
                      { "$ref": "https://schemas.test/pets.json#/components/schemas/Pet" },
                      { "type": "object", "properties": { "cute": { "type": "boolean" } } }
                    ]
                  },
                  "Kennel": {
                    "type": "object",
                    "properties": {
                      "dogs": {
                        "type": "array",
                        "items": { "$ref": "https://schemas.test/pets.json#/components/schemas/Dog" }
                      }
                    }
                  }
                }
              }
            }
            """,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["https://schemas.test/pets.json"] =
                    """
                    {
                      "components": {
                        "schemas": {
                          "Pet": {
                            "type": "object",
                            "discriminator": {
                              "propertyName": "kind",
                              "mapping": { "dog": "#/components/schemas/Dog" }
                            },
                            "properties": { "kind": { "type": "string" } }
                          },
                          "Dog": {
                            "allOf": [
                              { "$ref": "#/components/schemas/Pet" },
                              { "type": "object", "properties": { "bark": { "type": "string" } } }
                            ]
                          }
                        }
                      }
                    }
                    """,
            },
            reads);

        // One GET answers every reference the run makes: the local mapping, the local subtype's base
        // and the local property that names the remote subtype.
        Assert.Equal(1, reads["https://schemas.test/pets.json"]);
        Assert.Empty(spec.UntypedReferences);

        var pet = spec.ByName["Pet"];
        Assert.Equal(["Dog", "Kitten"], pet.Children);
        Assert.Equal("Dog", pet.DiscriminatorMapping["dog"]);
        Assert.Equal("Pet", spec.ByName["Dog"].BaseName);
        Assert.Equal("Pet", spec.ByName["Kitten"].BaseName);

        // A local mapping that names another document's schema now names the model it was imported
        // as, so the subtype it points at is the one the hierarchy holds.
        Assert.Equal("Dog", spec.ByName["Animal"].DiscriminatorMapping["dog"]);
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

        Assert.Contains("Task<ApiResponse<JsonElement>> GetXAsync(", client);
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
                    "required": true,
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

        Assert.Contains("Task<ApiResponse<Contracts.Document>> PostDocumentsAsync(", client);
        Assert.Contains("Contracts.Document body", client);
        Assert.Contains("SendRequiredEnvelopeAsync<Contracts.Document>(request, HttpCompletionOption.ResponseContentRead, cancellationToken)", client);
        Assert.DoesNotContain("using Api.Contracts;", client);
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
    public void Emit_ReturnsTheUnionValueOfATypeUnionResponse()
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

        Assert.Contains("Task<ApiResponse<Contracts.UnionValue>> GetXAsync(", client);
        Assert.Contains(
            "return await SendRequiredEnvelopeAsync<Contracts.UnionValue>(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);",
            client);
        Assert.DoesNotContain("?? default!", client);
    }

    [Fact]
    public void Emit_KeepsACaseVariantPathOnItsOwnRoute()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/user_group": {
                  "get": { "responses": { "204": { "description": "done" } } }
                },
                "/userGroup": {
                  "get": { "responses": { "204": { "description": "done" } } }
                },
                "/issues/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/Issues/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/issues/issues": {
                  "get": { "responses": { "204": { "description": "done" } } }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var directory = Scratch();
        try
        {
            Emitted.Write(new ApiSurfaceEmitter(directory).Emit());
            Emitted.Write(new ApiEndpointsEmitter(Plan(spec), directory).Emit());
            Emitted.Write(new ClientEmitter(Plan(spec), directory, OperationNaming.Assign(spec.Operations)).Emit());

            var userGroup = Read(directory, "UserGroup", "UserGroupEndpoints.cs");
            Assert.Contains("""public const string Base = "userGroup";""", userGroup);
            Assert.Contains("""public const string Base2 = "user_group";""", userGroup);

            var issues = Read(directory, "Issues", "IssuesEndpoints.cs");
            Assert.Contains("""public const string ById = Base + "/{id}";""", issues);
            Assert.Contains("""public const string IssuesById = "issues/{id}";""", issues);
            Assert.Contains("""public const string IssuesIssues = "issues/issues";""", issues);

            var client = Read(directory, "UserGroup", "UserGroupClient.cs");
            Assert.Contains("BuildUri(ApiEndpoints.UserGroup.Base2, null)", client);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_PutsTheVersionSegmentIntoTheSliceBase()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/v1/customers": {
                  "get": { "responses": { "204": { "description": "done" } } }
                },
                "/v1/customers/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var directory = Scratch();
        try
        {
            Emitted.Write(new ApiEndpointsEmitter(Plan(spec), directory).Emit());
            Emitted.Write(new ClientEmitter(Plan(spec), directory, OperationNaming.Assign(spec.Operations)).Emit());

            var endpoints = Read(directory, "Customers", "CustomersEndpoints.cs");
            Assert.Contains("""public const string Base = "v1/customers";""", endpoints);
            Assert.Contains("""public const string ById = Base + "/{id}";""", endpoints);
            Assert.DoesNotContain("Base2", endpoints);

            var client = Read(directory, "Customers", "CustomersClient.cs");
            Assert.Contains("BuildUri(ApiEndpoints.Customers.Base, null)", client);
            Assert.Contains(
                "BuildUri(BuildPath(ApiEndpoints.Customers.ById, Uri.EscapeDataString(id)), null)",
                client);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_FillsAPlaceholderThatSharesItsSegmentWithASuffix()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/v1/accounts/{Sid}.json": {
                  "get": {
                    "tags": ["Accounts"],
                    "parameters": [
                      { "name": "Sid", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var directory = Scratch();
        try
        {
            Emitted.Write(new ApiEndpointsEmitter(Plan(spec), directory).Emit());
            Emitted.Write(new ApiSurfaceEmitter(directory).Emit());
            Emitted.Write(new InterfaceEmitter(Plan(spec), directory, OperationNaming.Assign(spec.Operations)).Emit());
            Emitted.Write(new ClientEmitter(Plan(spec), directory, OperationNaming.Assign(spec.Operations)).Emit());

            var endpoints = Read(directory, "Accounts", "AccountsEndpoints.cs");
            Assert.Contains("""public const string Base = "v1/accounts";""", endpoints);
            Assert.Contains("""public const string BySidJson = Base + "/{Sid}.json";""", endpoints);

            // The value fills the placeholder where it sits, so the literal suffix stays behind it.
            var api = Read(directory, "Accounts", "AccountsApi.cs");
            Assert.Contains("GetV1AccountsBySidJsonAsync(\n        string sid,", api);

            var client = Read(directory, "Accounts", "AccountsClient.cs");
            Assert.Contains(
                "BuildUri(BuildPath(ApiEndpoints.Accounts.BySidJson, Uri.EscapeDataString(sid)), null)",
                client);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_EscapesAPathSegmentAndTheServiceNameInComments()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/alpha/things": {
                  "get": { "responses": { "204": { "description": "done" } } }
                },
                "/beta&co/items": {
                  "get": { "responses": { "204": { "description": "done" } } }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var settings = CodeGenSettings.Default with { ServiceName = "R&D" };
        var directory = Scratch();
        try
        {
            Emitted.Write(new ApiEndpointsEmitter(Plan(spec), directory, settings).Emit());
            Emitted.Write(new ApiSurfaceEmitter(directory, settings).Emit());

            var endpoints = Read(directory, "BetaCo", "BetaCoEndpoints.cs");
            Assert.Contains("/// <summary>Routes under <c>/beta&amp;co</c>.</summary>", endpoints);
            Assert.Contains(
                "/// <summary>Prefix shared by every route under <c>/beta&amp;co</c>.</summary>",
                endpoints);
            Assert.Contains("/// <summary>Route template <c>beta&amp;co/items</c>.</summary>", endpoints);
            Assert.DoesNotContain("beta&co</c>", endpoints);

            Assert.Contains(
                "/// <summary>The typed R&amp;D REST operations implemented by " +
                "<see cref=\"ApiClient\"/>.</summary>",
                Read(directory, "Shared", "IApi.cs"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_ImportsOnlyWhatTheFileNames()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/things": {
                  "get": { "responses": { "204": { "description": "done" } } }
                }
              },
              "components": {
                "schemas": {
                  "Empty": { "type": "object", "properties": {} },
                  "Plain": { "type": "object", "properties": { "name": { "type": "string" } } },
                  "Pack": {
                    "type": "object",
                    "properties": { "tags": { "type": "array", "items": { "type": "string" } } }
                  },
                  "Loose": { "type": "object", "properties": { "value": {} } }
                }
              }
            }
            """);

        var names = OperationNaming.Assign(spec.Operations);
        var directory = Scratch();
        try
        {
            Emitted.Write(ModelEmitter.Emit(
                Plan(spec), directory, ModelPlan.From(spec), CodeGenSettings.Default).Sources);
            Emitted.Write(new ApiSurfaceEmitter(directory).Emit());
            Emitted.Write(new ApiEndpointsEmitter(Plan(spec), directory).Emit());
            Emitted.Write(new InterfaceEmitter(Plan(spec), directory, names).Emit());
            Emitted.Write(new ClientEmitter(Plan(spec), directory, names).Emit());

            Assert.Empty(Imports(Read(directory, "Shared", "Empty.cs")));

            Assert.Equal(
                new[] { "System.Text.Json.Serialization" },
                Imports(Read(directory, "Shared", "Plain.cs")));

            Assert.Equal(
                new[] { "System.Collections.Generic", "System.Text.Json.Serialization" },
                Imports(Read(directory, "Shared", "Pack.cs")));

            Assert.Equal(
                new[] { "System.Text.Json", "System.Text.Json.Serialization" },
                Imports(Read(directory, "Shared", "Loose.cs")));

            Assert.Equal(new[] { "System.Net.Http" }, Imports(Read(directory, "Things", "ThingsClient.cs")));
            // The interface names the request hook, so it needs the same import the client does.
            Assert.Equal(new[] { "System.Net.Http" }, Imports(Read(directory, "Things", "ThingsApi.cs")));
            Assert.Empty(Imports(Read(directory, "Things", "ThingsEndpoints.cs")));
            Assert.Empty(Imports(Read(directory, "Shared", "IApi.cs")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Emit_ReadsASchemaWrittenInAnotherFile()
    {
        var spec = LoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Shelter": {
                    "type": "object",
                    "properties": { "pet": { "$ref": "pet.yaml#/components/schemas/Pet" } }
                  }
                }
              }
            }
            """,
            ("pet.yaml",
             """
             components:
               schemas:
                 Pet:
                   type: object
                   properties:
                     name:
                       type: string
             """));

        Assert.Equal("name", spec.ByName["Pet"].Properties.Single().JsonName);

        var reference = SchemaTypes.Reference(spec.ByName["Shelter"].Properties.Single().Schema);
        Assert.Equal("#/components/schemas/Pet", reference);
        Assert.Equal("Pet", Plan(spec).TypeNameOf(reference!));
        Assert.Empty(spec.UntypedReferences);
    }

    [Fact]
    public void Emit_ReadsAParameterBodyAndResponseWrittenInAnotherFile()
    {
        var spec = LoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {
                "/pets": {
                  "post": {
                    "parameters": [ { "$ref": "sub/shared.yaml#/components/parameters/Page" } ],
                    "requestBody": { "$ref": "sub/shared.yaml#/components/requestBodies/Payload" },
                    "responses": { "200": { "$ref": "sub/shared.yaml#/components/responses/Ok" } }
                  }
                }
              }
            }
            """,
            ("pet.yaml",
             """
             components:
               schemas:
                 Pet:
                   type: object
                   properties:
                     name:
                       type: string
             """),
            (Path.Combine("sub", "shared.yaml"),
             """
             components:
               schemas:
                 Page:
                   type: object
                   properties:
                     items:
                       type: array
                       items:
                         type: string
               parameters:
                 Page:
                   name: page
                   in: query
                   schema:
                     type: integer
               requestBodies:
                 Payload:
                   content:
                     application/json:
                       schema:
                         $ref: ../pet.yaml#/components/schemas/Pet
               responses:
                 Ok:
                   description: ok
                   content:
                     application/json:
                       schema:
                         $ref: '#/components/schemas/Page'
             """));

        var operation = spec.Operations.Single();
        Assert.Equal("page", operation.QueryParameters.Single().Name);
        Assert.Equal("integer", SchemaTypes.Name(operation.QueryParameters.Single().Schema));

        Assert.Equal("application/json", operation.Body!.ContentType);
        Assert.Equal(
            "#/components/schemas/Pet",
            SchemaTypes.Reference(operation.Body.Schema));
        Assert.Equal("Pet", Plan(spec).TypeNameOf(SchemaTypes.Reference(operation.Body.Schema)!));

        Assert.Equal(
            "#/components/schemas/Page",
            SchemaTypes.Reference(operation.Response.Schema!.Value));
        Assert.Equal("items", spec.ByName["Page"].Properties.Single().JsonName);
    }

    [Fact]
    public void Emit_SuffixesAnImportedComponentWhoseNameIsTaken()
    {
        var spec = LoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "type": "object", "properties": { "id": { "type": "string" } } },
                  "Shelter": {
                    "type": "object",
                    "properties": { "pet": { "$ref": "pet.yaml#/components/schemas/Pet" } }
                  }
                }
              }
            }
            """,
            ("pet.yaml",
             """
             components:
               schemas:
                 Pet:
                   type: object
                   properties:
                     name:
                       type: string
             """));

        Assert.Equal("id", spec.ByName["Pet"].Properties.Single().JsonName);
        Assert.Equal("name", spec.ByName["Pet2"].Properties.Single().JsonName);
        Assert.Equal(
            "#/components/schemas/Pet2",
            SchemaTypes.Reference(spec.ByName["Shelter"].Properties.Single().Schema));
    }

    [Fact]
    public void Emit_LeavesARemoteReferenceAndAPayloadReferenceAlone()
    {
        var spec = LoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Thing": {
                    "type": "object",
                    "properties": {
                      "remote": { "$ref": "https://example.test/pet.yaml#/components/schemas/Pet" },
                      "sample": {
                        "type": "object",
                        "example": { "$ref": "missing.yaml#/components/schemas/Nope" }
                      }
                    }
                  }
                }
              }
            }
            """);

        Assert.Single(spec.Schemas);
        Assert.Equal(
            "https://example.test/pet.yaml#/components/schemas/Pet",
            SchemaTypes.Reference(spec.ByName["Thing"].Properties.Single(property => property.JsonName == "remote").Schema));
        Assert.Equal(
            "missing.yaml#/components/schemas/Nope",
            spec.ByName["Thing"].Properties.Single(property => property.JsonName == "sample").Schema
                .GetProperty("example").GetProperty("$ref").GetString());
    }

    [Fact]
    public void Emit_ReadsAFileThatReferencesItself()
    {
        var spec = LoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Tree": {
                    "type": "object",
                    "properties": { "node": { "$ref": "node.yaml#/components/schemas/Node" } }
                  }
                }
              }
            }
            """,
            ("node.yaml",
             """
             components:
               schemas:
                 Node:
                   type: object
                   properties:
                     child:
                       $ref: '#/components/schemas/Node'
             """));

        Assert.Equal(2, spec.Schemas.Count);
        Assert.Equal(
            "#/components/schemas/Node",
            SchemaTypes.Reference(spec.ByName["Node"].Properties.Single().Schema));
    }

    [Fact]
    public void Load_ReportsAReferencedFileThatDoesNotExist()
    {
        var failure = TryLoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "$ref": "missing.yaml#/components/schemas/Pet" }
                }
              }
            }
            """);

        Assert.True(failure.Failed);
        Assert.IsType<DocumentFailure.MissingDocument>(failure.Failure);
        Assert.Contains("missing.yaml", failure.Failure.Message);
        Assert.Contains("does not exist", failure.Failure.Message);
    }

    [Fact]
    public void Load_ReportsAReferenceThatResolvesToNothing()
    {
        var failure = TryLoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "$ref": "pet.yaml#/components/schemas/Nope" }
                }
              }
            }
            """,
            ("pet.yaml",
             """
             components:
               schemas:
                 Pet:
                   type: object
             """));

        Assert.True(failure.Failed);
        Assert.IsType<DocumentFailure.UnresolvedReference>(failure.Failure);
        Assert.Contains("pet.yaml#/components/schemas/Nope", failure.Failure.Message);
        Assert.Contains("does not resolve", failure.Failure.Message);
    }

    [Fact]
    public void Load_ReportsAReferencedFileThatIsNotADocument()
    {
        var failure = TryLoadFiles(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "Split", "version": "1.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "$ref": "pet.yaml#/components/schemas/Pet" }
                }
              }
            }
            """,
            ("pet.yaml", "!!int abc"));

        Assert.True(failure.Failed);
        Assert.IsType<DocumentFailure.UnreadableDocument>(failure.Failure);
        Assert.Contains("pet.yaml", failure.Failure.Message);
        Assert.Contains("could not be read", failure.Failure.Message);
        Assert.Contains("the document is not valid YAML", failure.Failure.Message);
    }

    /// <summary>
    /// Loads a document split across files and answers the failure rather than throwing, so a test
    /// can read what a reference that names nothing reports.
    /// </summary>
    private static Result<Spec, DocumentFailure> TryLoadFiles(
        string root,
        params (string Path, string Text)[] files)
    {
        var directory = Scratch();
        try
        {
            foreach (var (path, text) in files)
            {
                var file = Path.Combine(directory, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text);
            }

            var rootPath = Path.Combine(directory, "openapi.json");
            File.WriteAllText(rootPath, root);
            return SpecLoader.Load(rootPath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static Spec LoadFiles(string root, params (string Path, string Text)[] files) =>
        TryLoadFiles(root, files).Value;

    /// <summary>
    /// Loads a document whose remote references are answered from <paramref name="served"/>, counting
    /// the URLs the run asks for, so a test can prove one fetch serves every reference into it.
    /// </summary>
    private static Spec LoadRemote(
        string root,
        IReadOnlyDictionary<string, string> served,
        IDictionary<string, int> reads)
    {
        var directory = Scratch();
        try
        {
            var path = Path.Combine(directory, "openapi.json");
            File.WriteAllText(path, root);
            return SpecLoader.Load(
                path,
                url =>
                {
                    reads[url] = reads.TryGetValue(url, out var seen) ? seen + 1 : 1;
                    return served.TryGetValue(url, out var text)
                        ? SpecDocument.TryParse(text)
                        : Result<JsonObject, DocumentFailure>.Fail(
                            new DocumentFailure.MissingDocument(url, url));
                }).Value;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The plain namespace imports a file carries, so an alias declaration is not one of them.</summary>
    private static string[] Imports(string text) => text
        .Split('\n')
        .Select(static line => line.TrimEnd('\r'))
        .Where(static line => line.StartsWith("using ", StringComparison.Ordinal))
        .Where(static line => !line.Contains('='))
        .Select(static line => line["using ".Length..^1])
        .ToArray();

    /// <summary>
    /// A generated file's text with CRLF folded to LF. The writer ends every line with CRLF, so an
    /// assertion that spans a line break reads one convention rather than two.
    /// </summary>
    private static string ReadGenerated(string path) =>
        File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Read(string directory, string folder, string fileName) =>
        ReadGenerated(Path.Combine(directory, folder, fileName));

    [Fact]
    public void Emit_NamesScalarArrayAndBooleanRootsAtABodyAndAResponse()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Roots", "version": "1" },
              "paths": {
                "/roots": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Names" } } }
                      }
                    }
                  },
                  "post": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Flag" } } }
                      }
                    }
                  },
                  "put": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Count" } } }
                      }
                    }
                  },
                  "patch": {
                    "requestBody": {
                    "required": true,
                      "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Names" } } }
                    },
                    "responses": { "204": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Names": { "type": "array", "items": { "type": "string" } },
                  "Flag": { "type": "boolean" },
                  "Count": { "type": "integer" }
                }
              }
            }
            """);

        var client = EmitClient(spec);

        Assert.Contains("Task<ApiResponse<Contracts.Names>> GetRootsAsync(", client);
        Assert.Contains("Task<ApiResponse<Contracts.Flag>> PostRootsAsync(", client);
        Assert.Contains("Task<ApiResponse<Contracts.Count>> PutRootsAsync(", client);
        Assert.Contains("Contracts.Names body", client);
    }

    [Fact]
    public void Emit_KeepsARequiredPropertyNullableWhenItsSchemaReferenceAllowsNull()
    {
        var model = EmitModel(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Nulls", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Doc": {
                    "type": "object",
                    "required": [ "name", "inline" ],
                    "properties": {
                      "name": { "$ref": "#/components/schemas/Name" },
                      "inline": { "type": [ "string", "null" ] }
                    }
                  },
                  "Name": { "type": [ "string", "null" ] }
                }
              }
            }
            """,
            "Doc");

        // A required property whose schema reference allows null stays nullable: the root is carried by
        // the type named after it, and the reference keeps the `?` that type allows.
        Assert.Contains("public Name? Name { get; init; }", model);
        Assert.Contains("public string? Inline { get; init; }", model);
        Assert.DoesNotContain("public required Name Name { get; init; }", model);
    }

    [Fact]
    public void Emit_ReadsADefsContainerBelowAComponentItemsAndAParameterSchema()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Defs", "version": "1" },
              "paths": {
                "/q": {
                  "get": {
                    "parameters": [
                      {
                        "name": "q",
                        "in": "query",
                        "schema": {
                          "$ref": "#/paths/~1q/get/parameters/0/schema/$defs/Deep",
                          "$defs": { "Deep": { "type": "object", "properties": { "v": { "type": "integer" } } } }
                        }
                      }
                    ],
                    "responses": { "204": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Listed": {
                    "type": "array",
                    "items": {
                      "$ref": "#/components/schemas/Listed/items/$defs/Z",
                      "$defs": { "Z": { "type": "object", "properties": { "n": { "type": "string" } } } }
                    }
                  },
                  "Holder": {
                    "type": "object",
                    "properties": { "listed": { "$ref": "#/components/schemas/Listed" } }
                  }
                }
              }
            }
            """);

        Assert.Contains("ListedZ", spec.ByName.Keys);
        Assert.Contains("QDeep", spec.ByName.Keys);
        Assert.DoesNotContain(
            "#/components/schemas/Listed/items/$defs/Z",
            spec.UntypedReferences);
        Assert.DoesNotContain(
            "#/paths/~1q/get/parameters/0/schema/$defs/Deep",
            spec.UntypedReferences);
    }

    [Fact]
    public void Emit_TypesAParameterWhoseSchemaRefsARootDefsMember()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Defs", "version": "1" },
              "$defs": { "Count": { "type": "integer" } },
              "paths": {
                "/y": {
                  "get": {
                    "parameters": [
                      { "name": "count", "in": "query", "schema": { "$ref": "#/$defs/Count" } }
                    ],
                    "responses": { "204": { "description": "ok" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var client = EmitClient(spec);

        Assert.Contains("int? count = null", client);
        Assert.DoesNotContain("#/$defs/Count", spec.UntypedReferences);
    }

    [Fact]
    public void Emit_PutsARequiredQueryParameterBeforeAnOptionalMultipartPart()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Upload", "version": "1" },
              "paths": {
                "/upload": {
                  "post": {
                    "parameters": [
                      { "name": "label", "in": "query", "required": true, "schema": { "type": "string" } }
                    ],
                    "requestBody": {
                    "required": true,
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "required": [ "file" ],
                            "properties": {
                              "file": { "type": "string", "format": "binary" },
                              "caption": { "type": "string" }
                            }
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
            """);

        var fileIndex = client.IndexOf("Stream file", StringComparison.Ordinal);
        var labelIndex = client.IndexOf("string label", StringComparison.Ordinal);
        var captionIndex = client.IndexOf("string? caption", StringComparison.Ordinal);
        Assert.True(fileIndex >= 0, client);
        Assert.True(labelIndex > fileIndex, client);
        Assert.True(captionIndex > labelIndex, client);
    }

    [Fact]
    public void Emit_EscapesAnOperationSummaryOnce()
    {
        var api = EmitApi(
            Load(
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "Docs", "version": "1" },
                  "paths": {
                    "/things": {
                      "get": {
                        "summary": "A & B <sorted>",
                        "responses": { "204": { "description": "ok" } }
                      }
                    }
                  },
                  "components": { "schemas": {} }
                }
                """));

        Assert.Contains("/// <summary>A &amp; B &lt;sorted&gt;</summary>", api);
        Assert.DoesNotContain("&amp;amp;", api);
    }

    [Fact]
    public void Emit_HoistsALongDefaultOutOfTheSignature()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Fields", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "parameters": [
                      { "name": "fields", "in": "query", "schema": { "type": "string", "default": "$type,id,created,updated,summary,description,project,reporter,attachments" } },
                      { "name": "top", "in": "query", "schema": { "type": "integer", "default": 10 } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/issues/all": {
                  "get": {
                    "parameters": [
                      { "name": "fields", "in": "query", "schema": { "type": "string", "default": "$type,id,created,updated,summary,description,project,reporter,attachments" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);
        var client = EmitClient(spec);
        var api = EmitApi(spec);

        // A short default reads better in place, so only the long one is hoisted, and the constant
        // is named after the resource group and the parameter.
        Assert.Contains("string? fields = ParameterDefaults.IssuesFields,", client);
        Assert.Contains("int? top = 10,", client);
        Assert.Contains("string? fields = ParameterDefaults.IssuesFields,", api);

        // Two operations that default to one field list share its constant, and the constants live
        // in one file shared by the document rather than beside a slice's declarations.
        Assert.DoesNotContain("class ParameterDefaults", client);
        Assert.DoesNotContain("class ParameterDefaults", api);
    }

    /// <summary>
    /// One field list that two resource groups default to is named after the response it describes,
    /// so an admin route and an issues route reading the same value take the name of the component
    /// rather than the name of whichever group the document lists first.
    /// </summary>
    [Fact]
    public void HoistedDefaults_TakeTheNameOfTheComponentTheSharedValueDescribes()
    {
        const string fields = "$type,id,created,updated,summary,description,project,reporter,attachments";
        var spec = Load(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "Fields", "version": "1" },
              "paths": {
                "/admin/projects/{id}/issues": {
                  "get": {
                    "tags": [ "Admin" ],
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } },
                      { "name": "fields", "in": "query", "schema": { "type": "string", "default": "{{fields}}" } }
                    ],
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Issue" } }
                          }
                        }
                      }
                    }
                  }
                },
                "/issues": {
                  "get": {
                    "tags": [ "Issues" ],
                    "parameters": [
                      { "name": "fields", "in": "query", "schema": { "type": "string", "default": "{{fields}}" } }
                    ],
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Issue" } }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Issue": { "type": "object", "properties": { "id": { "type": "string" } } }
                }
              }
            }
            """);

        var defaults = ParameterDefaults.For(spec.Operations);

        var declaration = Assert.Single(defaults.Declarations);
        Assert.Equal("IssueFields", declaration.Name);
        Assert.All(
            spec.Operations.SelectMany(static operation => operation.QueryParameters),
            parameter => Assert.Equal("IssueFields", defaults.Names[parameter]));
    }

    [Fact]
    public void Emit_WritesTheDescriptionOnceAndInheritsItOnTheClient()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Docs", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "parameters": [
                      { "name": "query", "in": "query", "description": "The search query.", "schema": { "type": "string" } },
                      { "name": "fields", "in": "query", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);
        var client = EmitClient(spec);
        var api = EmitApi(spec);

        Assert.Contains("/// <inheritdoc cref=\"IApi.GetIssuesAsync\"/>", client);
        Assert.Contains("/// <remarks>HTTP GET /issues.</remarks>", client);
        Assert.DoesNotContain("/// <summary>", client);

        Assert.Contains("/// <summary>Sends GET /issues.</summary>", api);
        Assert.Contains("/// <param name=\"query\">The search query.</param>", api);
        // A parameter the document does not describe is not described by repeating its name, but
        // the tag stays: a member that documents one parameter must name them all.
        Assert.Contains("/// <param name=\"fields\"/>", api);
        Assert.DoesNotContain("/// <param name=\"fields\">", api);
    }

    [Fact]
    public void Emit_ReadsDocumentationMarkupAsProse()
    {
        var spec = Load(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Markup", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "parameters": [
                      { "name": "query", "in": "query", "description": "<p>First part.</p><p>Second &amp; last.</p>", "schema": { "type": "string" } },
                      { "name": "silent", "in": "query", "description": "Needs <control>Apply Commands Silently</control> permission.", "schema": { "type": "boolean" } },
                      { "name": "docs", "in": "query", "description": "See <a href=\"https://example.com/docs\">the docs</a> for more.", "schema": { "type": "string" } },
                      { "name": "escaped", "in": "query", "description": "&lt;p&gt;Escaped markup.&lt;/p&gt;", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);
        var api = EmitApi(spec);
        var record = EmitParameters(spec);

        Assert.Contains("/// <summary>First part. Second &amp; last.</summary>", record);
        Assert.Contains("/// <summary>Needs Apply Commands Silently permission.</summary>", record);
        Assert.Contains("/// <summary>See the docs (https://example.com/docs) for more.</summary>", record);
        Assert.Contains("/// <summary>Escaped markup.</summary>", record);
        Assert.Contains("/// <param name=\"parameters\">The query and header parameters of the operation.</param>", api);
        Assert.DoesNotContain("&lt;p&gt;", record);
        Assert.DoesNotContain("<control>", record);
    }

    [Fact]
    public void Emit_EndsAnOverLongDescriptionWithoutBreakingAWord()
    {
        var kept = "Short. " + new string('z', 300) + ".";
        var sentence = kept + " " + new string('t', 200) + " tail.";
        var words = string.Join(' ', Enumerable.Repeat("alpha", 100));
        var spec = Load(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "Long", "version": "1" },
              "paths": {
                "/issues": {
                  "get": {
                    "parameters": [
                      { "name": "sentence", "in": "query", "description": "{{sentence}} and then some more prose past the cap.", "schema": { "type": "string" } },
                      { "name": "words", "in": "query", "description": "{{words}}", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);
        var api = EmitApi(spec);

        // A sentence ends inside the cap, so the text stops there rather than mid-clause.
        Assert.Contains($"/// <param name=\"sentence\">{kept}</param>", api);
        // No sentence fits, so the cut lands on a whole word and says it was cut.
        Assert.Contains("alpha…</param>", api);
        Assert.DoesNotContain("...", api);
    }

    [Fact]
    public void Emit_WritesNoBlankLineBeforeTheClosingBrace()
    {
        var model = EmitModel(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Holder", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Holder": {
                    "type": "object",
                    "properties": {
                      "first": { "type": "string" },
                      "second": { "type": "string" }
                    }
                  }
                }
              }
            }
            """,
            "Holder");

        Assert.Contains("{ get; init; }\n\n", model);
        Assert.Contains("public string? Second { get; init; }\n}", model);
        Assert.DoesNotContain("{ get; init; }\n\n}", model);
    }

    [Fact]
    public void Emit_ImportsAContractsAliasInsteadOfQualifyingEveryReference()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {
                "/pets": {
                  "post": {
                    "requestBody": {
                    "required": true,
                      "content": {
                        "application/json": { "schema": { "$ref": "#/components/schemas/Pet" } }
                      }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/schemas/Pet" } }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": { "Pet": { "type": "object", "properties": { "name": { "type": "string" } } } }
              }
            }
            """);

        Assert.Contains("using Contracts = global::Api.Contracts;", client);
        Assert.Contains("Task<ApiResponse<Contracts.Pet>> PostPetsAsync(", client);
        Assert.Contains("Contracts.Pet body,", client);
        Assert.DoesNotContain("global::Api.Contracts.", client);
    }

    [Fact]
    public void Emit_ReturnsWithoutASuppressionOrACast()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Pets", "version": "1" },
              "paths": {
                "/pets": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Pet" } }
                          }
                        }
                      }
                    }
                  }
                },
                "/pets/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/schemas/Pet" } }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": { "Pet": { "type": "object", "properties": { "name": { "type": "string" } } } }
              }
            }
            """);

        // A list keeps the tolerant reading: an empty body names no entry.
        Assert.Contains(
            "return await SendArrayEnvelopeAsync<Contracts.Pet>(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);",
            client);
        Assert.DoesNotContain("return result ?? [];", client);
        // A single value cannot be expressed as null, so its read refuses an empty body.
        Assert.Contains(
            "return await SendRequiredEnvelopeAsync<Contracts.Pet>(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);",
            client);
        Assert.DoesNotContain("?? default!", client);
        Assert.DoesNotContain("Array.Empty", client);
        Assert.DoesNotContain("(IReadOnlyList<", client);
    }

    private static string EmitModel(string json, string schemaName)
    {
        var spec = Load(json);
        return EmitModel(spec, schemaName);
    }

    private static string EmitModel(Spec spec, string schemaName) => EmitModel(spec, schemaName, null);

    /// <summary>
    /// Emits one model, reporting a reference that named no schema into
    /// <paramref name="untyped"/>, the log the run shares between its stages.
    /// </summary>
    private static string EmitModel(Spec spec, string schemaName, ISet<string>? untyped)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(ModelEmitter.Emit(
                Plan(spec, untyped), directory, ModelPlan.From(spec), CodeGenSettings.Default).Sources);
            var typeName = spec.TypeNameOf(schemaName);
            return ReadGenerated(
                Directory.GetFiles(directory, $"{typeName}.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The parameter record the document's grouped operation writes.</summary>
    private static string EmitParameters(Spec spec)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(ParameterGroup.Emit(
                Plan(spec), directory, OperationNaming.Assign(spec.Operations), CodeGenSettings.Default).Sources);
            return ReadGenerated(
                Directory.GetFiles(directory, "*Parameters.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The response-header record the document's typed-header operation writes.</summary>
    private static string EmitResponseHeaders(Spec spec)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(ResponseHeaders.Emit(new ResponseHeadersRequest(
                Plan(spec),
                directory,
                OperationNaming.Assign(spec.Operations),
                CodeGenSettings.Default)).Sources);
            return ReadGenerated(
                Directory.GetFiles(directory, "*ResponseHeaders.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The response-links class the document's link-declaring operation writes.</summary>
    private static string EmitLinks(Spec spec)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(LinkRoutes.Emit(new LinkRoutesRequest(
                Plan(spec),
                directory,
                OperationNaming.Assign(spec.Operations),
                CodeGenSettings.Default)).Sources);
            return ReadGenerated(
                Directory.GetFiles(directory, "*Links.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The receiver interface the document's webhook writes.</summary>
    private static string EmitWebhookReceivers(Spec spec)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(WebhookReceivers.Emit(new WebhookReceiversRequest(
                Plan(spec),
                directory,
                CodeGenSettings.Default)).Sources);
            return ReadGenerated(
                Directory.GetFiles(directory, "*Receiver.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The callback route class the document's callback-declaring operation writes.</summary>
    private static string EmitCallbacks(Spec spec)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(CallbackRoutes.Emit(new CallbackRoutesRequest(
                Plan(spec),
                directory,
                OperationNaming.Assign(spec.Operations),
                CodeGenSettings.Default)).Sources);
            return ReadGenerated(
                Directory.GetFiles(directory, "*Callbacks.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string EmitClient(string json) => EmitClient(Load(json));

    private static string EmitClient(Spec spec) => EmitClient(spec, null);

    private static string EmitClient(Spec spec, ISet<string>? untyped)
    {
        var names = OperationNaming.Assign(spec.Operations);
        var directory = Scratch();
        try
        {
            Emitted.Write(new ApiSurfaceEmitter(directory).Emit());
            Emitted.Write(new ClientEmitter(Plan(spec, untyped), directory, names).Emit());
            return ReadGenerated(Directory.GetFiles(directory, "*Client.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The one slice interface a single-group document writes.</summary>
    private static string EmitApi(Spec spec)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(new InterfaceEmitter(Plan(spec), directory, OperationNaming.Assign(spec.Operations)).Emit());
            return ReadGenerated(
                Directory.GetFiles(directory, "*Api.cs", SearchOption.AllDirectories).Single());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string EmitApi(Spec spec, string group)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(new InterfaceEmitter(Plan(spec), directory, OperationNaming.Assign(spec.Operations)).Emit());
            return ReadGenerated(
                Directory.GetFiles(directory, $"{group}Api.cs", SearchOption.AllDirectories).Single());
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
