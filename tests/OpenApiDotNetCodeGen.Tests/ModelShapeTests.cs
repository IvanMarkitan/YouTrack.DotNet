namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the two shapes one document can ask a model to carry. A class both a request and a
/// response reach is written twice: the class the document declares keeps the members a server
/// answers and drops the ones only a caller writes, and a request-side class beside it keeps the
/// members a caller sends and drops the ones only a server sets. The <c>id</c> a caller names an
/// existing entity by stays in both shapes, because a link or attach body is written with it.
/// </summary>
public sealed class ModelShapeTests
{
    [Fact]
    public void Generate_AKindBothSidesReach_DropsTheReadOnlyMemberFromTheRequestAndTheWriteOnlyFromTheResponse()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, "widgets.openapi.json", BothWays);

            Assert.True(result.Succeeded);

            var response = One(result, Path.Combine("Models", "Widget", "Widget.cs"));
            Assert.Contains("public partial record Widget", response.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"id\")]", response.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"createdAt\")]", response.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"name\")]", response.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("[JsonPropertyName(\"secret\")]", response.Text, StringComparison.Ordinal);

            var request = One(result, Path.Combine("Models", "Requests", "WidgetRequest.cs"));
            Assert.Contains("public partial record WidgetRequest", request.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"name\")]", request.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"secret\")]", request.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("[JsonPropertyName(\"createdAt\")]", request.Text, StringComparison.Ordinal);

            // A body names an existing widget by its id, so the read-only tag does not take the
            // identity away: a client that cannot write {"id":"0-0"} cannot link or attach.
            Assert.Contains("[JsonPropertyName(\"id\")]", request.Text, StringComparison.Ordinal);

            // The operation carries both shapes: the body is the request one and the answer the
            // class the document declares, so neither side is handed the other's class.
            var client = One(result, Path.Combine("Features", "Widgets", "WidgetsClient.cs"));
            Assert.Contains("Contracts.WidgetRequest body", client.Text, StringComparison.Ordinal);
            Assert.Contains("ApiResponse<Contracts.Widget>", client.Text, StringComparison.Ordinal);

            // Both classes are serializer metadata, so a request class is written and read through
            // generated code rather than reflection.
            var metadata = Assert.Single(
                result.Files,
                file => file.Text.Contains("JsonSerializerContext", StringComparison.Ordinal));
            Assert.Contains(
                "[JsonSerializable(typeof(Contracts.Widget))]",
                metadata.Text,
                StringComparison.Ordinal);
            Assert.Contains(
                "[JsonSerializable(typeof(Contracts.WidgetRequest))]",
                metadata.Text,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_AKindOnlyOneSideReaches_IsWrittenOnceInThatSideShape()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, "widgets.openapi.json", RequestOnly);

            Assert.True(result.Succeeded);

            // One class serves the one direction it is used in, so no second name is emitted and the body
            // folder says which side it is written for.
            var request = One(result, Path.Combine("Models", "Requests", "Widget.cs"));
            Assert.Contains("public partial record Widget", request.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"secret\")]", request.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("[JsonPropertyName(\"createdAt\")]", request.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(
                result.Files,
                file => file.Path.EndsWith("WidgetRequest.cs", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_ADescendantBothSidesReach_DerivesItsRequestShapeFromItsBasesRequestShape()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, "leaves.openapi.json", Hierarchy);

            Assert.True(result.Succeeded);

            var baseRequest = One(result, Path.Combine("Models", "Requests", "NodeRequest.cs"));
            Assert.Contains("public partial record NodeRequest", baseRequest.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("[JsonPropertyName(\"createdAt\")]", baseRequest.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"secret\")]", baseRequest.Text, StringComparison.Ordinal);

            // A member the base's request class already writes is not written again: the child's
            // inheritance is read in the base's request shape, not the one the document declares.
            var leafRequest = One(result, Path.Combine("Models", "Requests", "LeafRequest.cs"));
            Assert.Contains(
                "public partial record LeafRequest : NodeRequest",
                leafRequest.Text,
                StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"title\")]", leafRequest.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("[JsonPropertyName(\"id\")]", leafRequest.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("[JsonPropertyName(\"secret\")]", leafRequest.Text, StringComparison.Ordinal);

            // The base's request class lists only the subtypes that have one, so the polymorphic
            // read of a request body cannot hand back a response-only shape.
            Assert.Contains(
                "[JsonDerivedType(typeof(LeafRequest), \"leaf\")]",
                baseRequest.Text,
                StringComparison.Ordinal);

            var baseResponse = One(result, Path.Combine("Models", "Node", "Node.cs"));
            Assert.Contains("[JsonPropertyName(\"id\")]", baseResponse.Text, StringComparison.Ordinal);
            Assert.Contains("[JsonPropertyName(\"createdAt\")]", baseResponse.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("[JsonPropertyName(\"secret\")]", baseResponse.Text, StringComparison.Ordinal);
            Assert.Contains(
                "[JsonDerivedType(typeof(Leaf), \"leaf\")]",
                baseResponse.Text,
                StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_AMemberNamesASplitModel_KeepsTheClassTheDocumentDeclares()
    {
        var root = Scratch();
        try
        {
            var result = Run(root, "owners.openapi.json", Nested);

            Assert.True(result.Succeeded);

            // Owner is split because an operation names it on both sides, but the member that names
            // it from another payload is a reference by identity and keeps the declared class.
            Assert.Contains(
                result.Files,
                file => file.Path.EndsWith(Path.Combine("Requests", "OwnerRequest.cs"), StringComparison.Ordinal));
            var request = One(result, Path.Combine("Models", "Requests", "WidgetRequest.cs"));
            Assert.Contains("public Owner? Owner { get; init; }", request.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("OwnerRequest", request.Text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static GeneratedSource One(GenerationResult result, string suffix) =>
        Assert.Single(
            result.Files,
            file => file.Path.EndsWith(suffix, StringComparison.Ordinal));

    /// <summary>
    /// Runs the generator over a document written into <paramref name="root"/>. The serializer
    /// context is part of what a run answers, so a full run proves the request class is metadata
    /// and not only a model on disk.
    /// </summary>
    private static GenerationResult Run(string root, string fileName, string document)
    {
        var specPath = Path.Combine(root, fileName);
        File.WriteAllText(specPath, document);
        return CodeGenerator.Generate(new GenerationOptions
        {
            SpecPath = specPath,
            SdkDirectory = Path.Combine(root, "sdk"),
            ContractsDirectory = Path.Combine(root, "contracts"),
        });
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

    private const string BothWays =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Widgets", "version": "1.0.0" },
          "servers": [ { "url": "https://widgets.example.test/api" } ],
          "paths": {
            "/widgets": {
              "post": {
                "tags": [ "Widgets" ],
                "summary": "Create a widget",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Widget" } }
                  }
                },
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Widget" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Widget": {
                "type": "object",
                "required": [ "name" ],
                "properties": {
                  "id": { "type": "string", "readOnly": true },
                  "createdAt": { "type": "string", "readOnly": true },
                  "name": { "type": "string" },
                  "secret": { "type": "string", "writeOnly": true }
                }
              }
            }
          }
        }
        """;

    private const string RequestOnly =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Widgets", "version": "1.0.0" },
          "servers": [ { "url": "https://widgets.example.test/api" } ],
          "paths": {
            "/widgets": {
              "post": {
                "tags": [ "Widgets" ],
                "summary": "Create a widget",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Widget" } }
                  }
                },
                "responses": { "204": { "description": "created" } }
              }
            }
          },
          "components": {
            "schemas": {
              "Widget": {
                "type": "object",
                "required": [ "name" ],
                "properties": {
                  "id": { "type": "string", "readOnly": true },
                  "createdAt": { "type": "string", "readOnly": true },
                  "name": { "type": "string" },
                  "secret": { "type": "string", "writeOnly": true }
                }
              }
            }
          }
        }
        """;

    private const string Hierarchy =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Leaves", "version": "1.0.0" },
          "servers": [ { "url": "https://leaves.example.test/api" } ],
          "paths": {
            "/leaves": {
              "post": {
                "tags": [ "Leaves" ],
                "summary": "Create a leaf",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Leaf" } }
                  }
                },
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Leaf" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Node": {
                "type": "object",
                "discriminator": {
                  "propertyName": "kind",
                  "mapping": { "leaf": "#/components/schemas/Leaf" }
                },
                "required": [ "kind" ],
                "properties": {
                  "kind": { "type": "string" },
                  "id": { "type": "string", "readOnly": true },
                  "createdAt": { "type": "string", "readOnly": true },
                  "secret": { "type": "string", "writeOnly": true }
                }
              },
              "Leaf": {
                "allOf": [
                  { "$ref": "#/components/schemas/Node" },
                  { "type": "object", "properties": { "title": { "type": "string" } } }
                ]
              }
            }
          }
        }
        """;

    private const string Nested =
        """
        {
          "openapi": "3.0.3",
          "info": { "title": "Owners", "version": "1.0.0" },
          "servers": [ { "url": "https://owners.example.test/api" } ],
          "paths": {
            "/widgets": {
              "post": {
                "tags": [ "Widgets" ],
                "summary": "Create a widget",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Widget" } }
                  }
                },
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Widget" } }
                    }
                  }
                }
              }
            },
            "/owners": {
              "post": {
                "tags": [ "Owners" ],
                "summary": "Create an owner",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": { "schema": { "$ref": "#/components/schemas/Owner" } }
                  }
                },
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": { "schema": { "$ref": "#/components/schemas/Owner" } }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Widget": {
                "type": "object",
                "required": [ "name" ],
                "properties": {
                  "name": { "type": "string" },
                  "secret": { "type": "string", "writeOnly": true },
                  "owner": { "$ref": "#/components/schemas/Owner" }
                }
              },
              "Owner": {
                "type": "object",
                "required": [ "name" ],
                "properties": {
                  "id": { "type": "string", "readOnly": true },
                  "createdAt": { "type": "string", "readOnly": true },
                  "name": { "type": "string" }
                }
              }
            }
          }
        }
        """;
}