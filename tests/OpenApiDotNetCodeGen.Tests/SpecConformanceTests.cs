using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the OpenAPI 3.2 reading rules: JSON and YAML, the query method and additional
/// operations, header/cookie/querystring parameters, response ranges and media type selection.
/// </summary>
public sealed class SpecConformanceTests
{
    [Fact]
    public void Load_ReadsYamlWithYaml12ScalarTypes()
    {
        var spec = LoadYaml(
            """
            openapi: 3.2.1
            info:
              title: Documents
              version: "1.0"
            servers:
              - url: https://{host}/{base}
                variables:
                  host:
                    default: api.example.com
                  base:
                    default: v2
            paths:
              /documents:
                get:
                  responses:
                    '200':
                      description: ok
                      content:
                        application/json:
                          schema:
                            $ref: '#/components/schemas/Document'
            components:
              schemas:
                Document:
                  type: object
                  required: [pages]
                  properties:
                    pages:
                      type: integer
                    active:
                      type: boolean
            """);

        Assert.Equal("https://api.example.com/v2/", spec.DefaultBaseUrl);
        Assert.Single(spec.Operations);
        var document = spec.ByName["Document"];
        Assert.Contains("pages", document.Required);
        Assert.Equal("integer", SchemaTypes.Name(
            document.Properties.Single(property => property.JsonName == "pages").Schema));
        Assert.Equal("boolean", SchemaTypes.Name(
            document.Properties.Single(property => property.JsonName == "active").Schema));
    }

    [Fact]
    public void Load_ReadsTheSameDocumentFromJsonAndYaml()
    {
        const string json =
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "page", "in": "query", "schema": { "type": "integer" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object" } } }
            }
            """;

        const string yaml =
            """
            openapi: 3.2.1
            info:
              title: Documents
              version: "1.0"
            paths:
              /documents:
                get:
                  parameters:
                    - name: page
                      in: query
                      schema: { type: integer }
                  responses:
                    '204':
                      description: done
            components:
              schemas:
                Document: { type: object }
            """;

        var fromJson = LoadJson(json);
        var fromYaml = LoadYaml(yaml);

        Assert.Equal(fromJson.Schemas.Select(schema => schema.Name), fromYaml.Schemas.Select(schema => schema.Name));
        Assert.Equal(
            fromJson.Operations.Select(operation => (operation.Path, operation.Verb)),
            fromYaml.Operations.Select(operation => (operation.Path, operation.Verb)));
        Assert.Equal(
            fromJson.Operations[0].QueryParameters.Select(parameter => parameter.Name),
            fromYaml.Operations[0].QueryParameters.Select(parameter => parameter.Name));
    }

    [Fact]
    public void Load_ReadsTheQueryMethodAndAdditionalOperations()
    {
        var spec = LoadJson(OperationsDocument);
        var names = OperationNaming.Assign(spec.Operations);
        var client = EmitClient(spec);

        Assert.Equal(["COPY", "get", "query"], spec.Operations.Select(operation => operation.Verb));
        Assert.Equal(
            "QueryDocumentsAsync",
            names[spec.Operations.Single(operation => operation.Verb == "query")]);
        Assert.Equal(
            "CopyDocumentsAsync",
            names[spec.Operations.Single(operation => operation.Verb == "COPY")]);
        Assert.Contains("new HttpMethod(\"QUERY\")", client);
        Assert.Contains("new HttpMethod(\"COPY\")", client);
    }

    [Fact]
    public void Load_ReadsAnAdditionalOperationWhoseKeyIsATokenButNoKnownVerb()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "servers": [{ "url": "https://example.test/api" }],
              "paths": {
                "/documents": {
                  "additionalOperations": {
                    "M-SEARCH": { "responses": { "204": { "description": "done" } } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Equal(["M-SEARCH"], spec.Operations.Select(operation => operation.Verb));
        Assert.Contains("new HttpMethod(\"M-SEARCH\")", EmitClient(spec));
    }

    [Fact]
    public void Load_FollowsAPathItemRefChainLongerThanEightHops()
    {
        var pathItems = new JsonObject();
        for (var index = 1; index < 9; index++)
        {
            pathItems[$"P{index}"] = new JsonObject
            {
                ["$ref"] = $"#/components/pathItems/P{index + 1}",
            };
        }

        pathItems["P9"] = new JsonObject
        {
            ["get"] = new JsonObject
            {
                ["summary"] = "Nine hops",
                ["responses"] = new JsonObject
                {
                    ["204"] = new JsonObject { ["description"] = "done" },
                },
            },
        };

        var document = new JsonObject
        {
            ["openapi"] = "3.1.0",
            ["info"] = new JsonObject { ["title"] = "Documents", ["version"] = "1.0" },
            ["servers"] = new JsonArray { new JsonObject { ["url"] = "https://example.test/api" } },
            ["paths"] = new JsonObject
            {
                ["/a"] = new JsonObject { ["$ref"] = "#/components/pathItems/P1" },
            },
            ["components"] = new JsonObject
            {
                ["schemas"] = new JsonObject(),
                ["pathItems"] = pathItems,
            },
        };

        var spec = LoadJson(document.ToJsonString());

        var operation = Assert.Single(spec.Operations);
        Assert.Equal(("/a", "get"), (operation.Path, operation.Verb));
        Assert.Equal("Nine hops", operation.Summary);
    }

    [Fact]
    public void Load_ReadsHeaderCookieAndQueryStringParameters()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "If-None-Match", "in": "header", "schema": { "type": "string" } },
                      { "name": "session", "in": "cookie", "schema": { "type": "string" } },
                      {
                        "name": "filter",
                        "in": "querystring",
                        "content": {
                          "application/x-www-form-urlencoded": {
                            "schema": {
                              "type": "object",
                              "properties": { "title": { "type": "string" } }
                            }
                          }
                        }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var operation = spec.Operations[0];
        Assert.Equal(["If-None-Match"], operation.HeaderParameters.Select(parameter => parameter.Name));
        Assert.Equal(["session"], operation.CookieParameters.Select(parameter => parameter.Name));
        Assert.Equal("filter", operation.QueryStringParameter?.Name);
        Assert.Empty(operation.QueryParameters);

        var client = EmitClient(spec);
        Assert.Contains("request.Headers.TryAddWithoutValidation(\"If-None-Match\"", client);
        Assert.Contains("cookies.Add(\"session=\"", client);
        Assert.Contains("FormQueryString(filter)", client);
        Assert.Contains("JsonElement? filter = null", client);
    }

    [Fact]
    public void Load_IgnoresTheHeadersTheTransportOwns()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "Authorization", "in": "header", "schema": { "type": "string" } },
                      { "name": "X-Trace", "in": "header", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Equal(["X-Trace"], spec.Operations[0].HeaderParameters.Select(parameter => parameter.Name));
    }

    [Fact]
    public void Load_ReadsAContentDefinedParameter()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      {
                        "name": "page",
                        "in": "query",
                        "content": {
                          "application/json": { "schema": { "type": "integer" } }
                        }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var parameter = Assert.Single(spec.Operations[0].QueryParameters);
        Assert.Equal(QueryKind.Integer, QueryTyping.KindOf(parameter.Schema));
        Assert.Contains("int? page = null", EmitClient(spec));
    }

    [Fact]
    public void Load_PrefersJsonAndTheStructuredJsonSuffixForBodies()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/xml": { "schema": { "type": "string" } },
                        "application/vnd.api+json": {
                          "schema": { "$ref": "#/components/schemas/Document" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object" } } }
            }
            """);

        var body = Assert.IsType<BodyInfo>(spec.Operations[0].Body);
        Assert.Equal("application/vnd.api+json", body.ContentType);
        Assert.Equal(BodyKind.Json, body.Kind);
    }

    [Fact]
    public void Load_SelectsExactResponsesBeforeRangesAndDefault()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "exact",
                        "content": {
                          "application/json": { "schema": { "$ref": "#/components/schemas/Document" } }
                        }
                      },
                      "2XX": {
                        "description": "range",
                        "content": { "application/json": { "schema": { "type": "array", "items": { "type": "string" } } } }
                      },
                      "default": {
                        "description": "fallback",
                        "content": { "text/plain": { "schema": { "type": "string" } } }
                      }
                    }
                  },
                  "post": {
                    "responses": {
                      "2XX": {
                        "description": "range",
                        "content": { "application/json": { "schema": { "type": "array", "items": { "type": "string" } } } }
                      },
                      "default": { "description": "fallback" }
                    }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object" } } }
            }
            """);

        Assert.Equal("application/json", spec.Operations[0].Response.ContentType);
        Assert.Equal("application/json", spec.Operations[1].Response.ContentType);
        Assert.Equal("array", SchemaTypes.Name(spec.Operations[1].Response.Schema!.Value));
    }

    [Fact]
    public void Emit_UsesTextAndBinaryResponseHelpers()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/report": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "text/plain": { "schema": { "type": "string" } } }
                      }
                    }
                  }
                },
                "/archive": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/octet-stream": { "schema": { "type": "string", "format": "binary" } } }
                      }
                    }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("Task<ApiResponse<string>> GetReportAsync(", client);
        Assert.Contains("SendTextEnvelopeAsync(request", client);
        Assert.Contains("Task<ApiResponse<Stream>> GetArchiveAsync(", client);
        Assert.Contains("SendStreamEnvelopeAsync(request", client);
    }

    [Fact]
    public void Emit_UsesBinaryForAFormattedPayloadUnderAnyMediaType()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/upload-png": {
                  "post": {
                    "requestBody": {
                      "required": true,
                      "content": { "image/png": { "schema": { "type": "string", "format": "binary" } } }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/upload-pdf": {
                  "post": {
                    "requestBody": {
                      "required": true,
                      "content": { "application/pdf": { "schema": { "type": "string", "format": "binary" } } }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/upload-json": {
                  "post": {
                    "requestBody": {
                      "required": true,
                      "content": { "application/json": { "schema": { "type": "string", "format": "binary" } } }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/download-png": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "the image",
                        "content": { "image/png": { "schema": { "type": "string", "format": "binary" } } }
                      }
                    }
                  }
                },
                "/download-pdf": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "the document",
                        "content": { "application/pdf": { "schema": { "type": "string", "format": "binary" } } }
                      }
                    }
                  }
                },
                "/note": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "the note",
                        "content": { "text/plain": { "schema": { "type": "string" } } }
                      }
                    }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("Stream body,", client);
        Assert.Contains("request.Content = Progress(new StreamContent(body), progress);", client);
        Assert.Contains("MediaTypeHeaderValue.Parse(\"image/png\")", client);
        Assert.Contains("MediaTypeHeaderValue.Parse(\"application/pdf\")", client);
        Assert.Contains("Task<ApiResponse<Stream>> GetDownloadPngAsync(", client);
        Assert.Contains("Task<ApiResponse<Stream>> GetDownloadPdfAsync(", client);
        Assert.Contains("SendStreamEnvelopeAsync(request", client);
        Assert.Contains("JsonElement body,", client);
        Assert.Contains("JsonBody(body)", client);
        Assert.Contains("Task<ApiResponse<string>> GetNoteAsync(", client);
        Assert.DoesNotContain("StringContent(body, Encoding.UTF8, \"image/png\")", client);
    }

    [Fact]
    public void Emit_CarriesASchemaLessJsonResponseAsJsonElement()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/json": {
                  "get": {
                    "responses": {
                      "200": { "description": "ok", "content": { "application/json": { } } }
                    }
                  }
                },
                "/vendored": {
                  "get": {
                    "responses": {
                      "200": { "description": "ok", "content": { "application/vnd.documents+json": { } } }
                    }
                  }
                },
                "/text": {
                  "get": {
                    "responses": {
                      "200": { "description": "ok", "content": { "text/plain": { } } }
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
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("Task<ApiResponse<JsonElement>> GetJsonAsync(", client);
        Assert.Contains("Task<ApiResponse<JsonElement>> GetVendoredAsync(", client);
        Assert.Contains("SendEnvelopeAsync<JsonElement>(request", client);
        Assert.Contains("Task<ApiResponse<string>> GetTextAsync(", client);
        Assert.Contains("SendTextEnvelopeAsync(request", client);
        Assert.Contains("Task<ApiResponse> GetEmptyAsync(", client);
        Assert.Contains("Task<ApiResponse> GetNoneAsync(", client);
        Assert.DoesNotContain("Task GetJsonAsync(", client);
    }

    [Fact]
    public void Wire_NamesOneConcreteTypeWithoutParameters()
    {
        Assert.Equal("application/vnd.api+json", MediaTypes.Wire("application/vnd.api+json; version=1"));
        Assert.Equal("application/json", MediaTypes.Wire("Application/JSON; charset=utf-8"));
        Assert.Equal("text/plain", MediaTypes.Wire("text/plain; charset=utf-8"));
        Assert.Equal("application/json", MediaTypes.Wire("*/*"));
        Assert.Equal("application/json", MediaTypes.Wire("application/*+json"));
        Assert.Equal("text/plain", MediaTypes.Wire("text/*"));
        Assert.Equal("multipart/form-data", MediaTypes.Wire("multipart/*"));
        Assert.Equal("application/octet-stream", MediaTypes.Wire("application/*"));
    }

    [Fact]
    public void Emit_SendsTheMediaTypeOfAVendorJsonBody()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/vnd.api+json; version=1": {
                          "schema": { "$ref": "#/components/schemas/Document" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object" } } }
            }
            """);

        Assert.Contains("request.Content = JsonBody(body, \"application/vnd.api+json\");", client);
    }

    [Fact]
    public void Emit_WritesAParameterisedOrWildcardJsonBodyAsPlainJson()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/typed": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json; charset=utf-8": {
                          "schema": { "$ref": "#/components/schemas/Document" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/anything": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "*/*": { "schema": { "$ref": "#/components/schemas/Document" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object" } } }
            }
            """);

        Assert.Equal(2, client.Split("request.Content = JsonBody(body);").Length - 1);
        Assert.DoesNotContain("*/*", client);
        Assert.DoesNotContain("application/json; charset", client);
    }

    [Fact]
    public void Emit_LeavesAnOptionalBodyOutOfTheRequest()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "post": {
                    "parameters": [
                      { "name": "mode", "in": "query", "required": true, "schema": { "type": "string" } }
                    ],
                    "requestBody": {
                      "required": false,
                      "content": {
                        "application/json": { "schema": { "$ref": "#/components/schemas/Document" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object" } } }
            }
            """);

        // The body keeps its argument, defaulted after the required query parameter, and only a
        // supplied one is written as content, so leaving it out sends no content at all.
        Assert.Contains("string mode,", client);
        Assert.Contains("Contracts.Document? body = null", client);
        Assert.Contains("if (body is not null)", client);
        Assert.Contains("request.Content = JsonBody(body);", client);
        Assert.DoesNotContain("ArgumentNullException.ThrowIfNull(body)", client);
    }

    [Fact]
    public void Emit_WritesARequiredBodyAsARequiredArgument()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "required": true,
                      "content": {
                        "application/json": { "schema": { "$ref": "#/components/schemas/Document" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": { "Document": { "type": "object" } } }
            }
            """);

        Assert.Contains("Contracts.Document body,", client);
        Assert.Contains("ArgumentNullException.ThrowIfNull(body);", client);
        Assert.Contains("request.Content = JsonBody(body);", client);
        Assert.DoesNotContain("Contracts.Document? body", client);
    }

    [Fact]
    public void Emit_LeavesAnOptionalFormOutOfTheRequest()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "required": false,
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "required": ["name"],
                            "properties": {
                              "name": { "type": "string" },
                              "file": { "type": "string", "format": "binary" }
                            }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);

        // Every part of an optional body is optional, even one the schema lists as required, and
        // the form is attached only when a part was supplied.
        Assert.Contains("string? name = null", client);
        Assert.Contains("Stream? file = null", client);
        Assert.Contains("string? fileName = null", client);
        Assert.Contains("if (name is not null)", client);
        Assert.Contains("if (file is not null && fileName is not null)", client);
        Assert.Contains("if (form.Any()) request.Content = Progress(form, progress);", client);
    }

    [Fact]
    public void Emit_DropsTheParametersOfATextBody()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/text": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "text/plain; charset=utf-8": { "schema": { "type": "string" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/xml": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/xml; charset=utf-8": { "schema": { "type": "string" } }
                      }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("request.Content = new StringContent(body, Encoding.UTF8, \"text/plain\");", client);
        Assert.Contains("request.Content = new StringContent(body, Encoding.UTF8, \"application/xml\");", client);
        Assert.DoesNotContain("; charset", client);
    }

    [Fact]
    public void Load_ResolvesAPathItemReference()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": { "$ref": "#/components/pathItems/Documents" }
              },
              "components": {
                "pathItems": {
                  "Documents": {
                    "get": {
                      "summary": "List documents",
                      "responses": { "204": { "description": "done" } }
                    }
                  }
                },
                "schemas": {}
              }
            }
            """);

        var operation = Assert.Single(spec.Operations);
        Assert.Equal("get", operation.Verb);
        Assert.Equal("List documents", operation.Summary);
    }

    [Fact]
    public void Load_SubstitutesServerVariablesAndResolvesARelativeServer()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "$self": "https://api.example.com/v1/openapi.json",
              "servers": [{ "url": "../{version}", "variables": { "version": { "default": "v2" } } }],
              "paths": {},
              "components": { "schemas": {} }
            }
            """);

        Assert.Equal("https://api.example.com/v2/", spec.DefaultBaseUrl);
    }

    [Fact]
    public void Emit_PutsRequiredParametersBeforeOptionalOnes()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "page", "in": "query", "schema": { "type": "integer" } },
                      { "name": "If-Match", "in": "header", "required": true, "schema": { "type": "string" } },
                      { "name": "limit", "in": "query", "required": true, "schema": { "type": "integer" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("string ifMatch,", client);
        Assert.Contains("int limit,", client);
        Assert.Contains("int? page = null", client);
        Assert.True(
            client.IndexOf("int limit,", StringComparison.Ordinal) <
            client.IndexOf("int? page = null", StringComparison.Ordinal));
    }

    [Fact]
    public void Emit_DropsTheDefaultOfARequiredParameter()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "page", "in": "query", "schema": { "type": "integer" } },
                      {
                        "name": "filter",
                        "in": "query",
                        "required": true,
                        "schema": { "type": "string", "default": "open" }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("string filter,", client);
        Assert.DoesNotContain("\"open\"", client);
        Assert.True(
            client.IndexOf("string filter,", StringComparison.Ordinal) <
            client.IndexOf("int? page = null", StringComparison.Ordinal));
    }

    [Fact]
    public void Emit_HonorsAnEmptyStringDefault()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      { "name": "note", "in": "query", "schema": { "type": "string", "default": "" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("string? note = \"\"", client);
    }

    [Fact]
    public void Emit_EscapesADefaultCSharpCannotHoldOnOneLine()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      {
                        "name": "sep",
                        "in": "query",
                        "schema": { "type": "string", "default": "a\u2028b" }
                      },
                      {
                        "name": "tab",
                        "in": "query",
                        "schema": { "type": "string", "default": "a\tb" }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("string? sep = \"a\\u2028b\"", client);
        Assert.Contains("string? tab = \"a\\tb\"", client);
        Assert.DoesNotContain("a\u2028b", client);
        Assert.DoesNotContain("a\tb", client);
    }

    [Fact]
    public void Emit_SeedsAScalarDefaultIntoTheParametersRecord()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      {
                        "name": "flag",
                        "in": "query",
                        "schema": { "type": "boolean", "default": true }
                      },
                      {
                        "name": "page",
                        "in": "query",
                        "schema": { "type": "integer", "default": 3 }
                      },
                      {
                        "name": "since",
                        "in": "header",
                        "schema": { "type": "integer", "format": "int64", "default": -5 }
                      },
                      {
                        "name": "ratio",
                        "in": "query",
                        "schema": { "type": "number", "default": 1.5 }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var record = EmitParameters(spec);
        Assert.Contains("bool? Flag { get; init; } = true;", record);
        Assert.Contains("int? Page { get; init; } = 3;", record);
        Assert.Contains("long? Since { get; init; } = -5L;", record);
        Assert.Contains("string? Ratio { get; init; } = \"1.5\";", record);
    }

    [Fact]
    public void Emit_LeavesADefaultTheParameterTypeCannotHold()
    {
        var spec = LoadJson(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      {
                        "name": "tags",
                        "in": "query",
                        "schema": {
                          "type": "array",
                          "items": { "type": "string" },
                          "default": [ "open" ]
                        }
                      },
                      {
                        "name": "shape",
                        "in": "query",
                        "schema": { "type": "object", "default": { "kind": "flat" } }
                      },
                      {
                        "name": "huge",
                        "in": "query",
                        "schema": { "type": "integer", "default": 4294967296 }
                      },
                      {
                        "name": "none",
                        "in": "query",
                        "schema": { "type": "string", "default": null }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        var record = EmitParameters(spec);
        Assert.Contains("IReadOnlyList<string>? Tags { get; init; } = null;", record);
        Assert.Contains("string? Shape { get; init; } = null;", record);
        Assert.Contains("int? Huge { get; init; } = null;", record);
        Assert.Contains("string? None { get; init; } = null;", record);
    }

    [Fact]
    public void Emit_SerializesDelimitedQueryArrays()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [
                      {
                        "name": "ids",
                        "in": "query",
                        "style": "pipeDelimited",
                        "explode": false,
                        "schema": { "type": "array", "items": { "type": "string" } }
                      },
                      {
                        "name": "tags",
                        "in": "query",
                        "style": "form",
                        "explode": false,
                        "schema": { "type": "array", "items": { "type": "string" } }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("""queryParameters.Add(new("ids", string.Join("|", ids)));""", client);
        Assert.Contains("""queryParameters.Add(new("tags", string.Join(",", tags)));""", client);
    }

    [Fact]
    public void Emit_SerializesAPathParameterInItsDeclaredStyle()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/plain/{value}": {
                  "get": {
                    "parameters": [
                      { "name": "value", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/labelled/{value}": {
                  "get": {
                    "parameters": [
                      {
                        "name": "value",
                        "in": "path",
                        "required": true,
                        "style": "label",
                        "schema": { "type": "string" }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/matrixed/{value}": {
                  "get": {
                    "parameters": [
                      {
                        "name": "value",
                        "in": "path",
                        "required": true,
                        "style": "matrix",
                        "schema": { "type": "string" }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains(
            "BuildUri(BuildPath(ApiEndpoints.Plain.ByValue, Uri.EscapeDataString(value)), null)",
            client);
        Assert.Contains(
            "BuildUri(BuildPath(ApiEndpoints.Labelled.ByValue, \".\" + Uri.EscapeDataString(value)), null)",
            client);
        Assert.Contains(
            "BuildUri(BuildPath(ApiEndpoints.Matrixed.ByValue, \";value=\" + Uri.EscapeDataString(value)), null)",
            client);
    }

    [Fact]
    public void Emit_SerializesAPathListInItsDeclaredStyle()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/labels/{ids}": {
                  "get": {
                    "parameters": [
                      {
                        "name": "ids",
                        "in": "path",
                        "required": true,
                        "style": "label",
                        "explode": false,
                        "schema": { "type": "array", "items": { "type": "string" } }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/points/{ids}": {
                  "get": {
                    "parameters": [
                      {
                        "name": "ids",
                        "in": "path",
                        "required": true,
                        "style": "matrix",
                        "explode": true,
                        "schema": { "type": "array", "items": { "type": "string" } }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("IReadOnlyList<string> ids,", client);
        Assert.Contains(
            "\".\" + string.Join(\",\", ids.Select(static idsEntry => Uri.EscapeDataString(idsEntry)))",
            client);
        Assert.Contains(
            "string.Join(\";\", ids.Select(static idsEntry => \";ids=\" + Uri.EscapeDataString(idsEntry)))",
            client);
    }

    [Fact]
    public void Emit_SerializesAHeaderObjectTheWayExplodeNamesIt()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/range": {
                  "get": {
                    "parameters": [
                      {
                        "name": "X-Range",
                        "in": "header",
                        "explode": true,
                        "schema": {
                          "type": "object",
                          "properties": { "from": { "type": "string" }, "to": { "type": "string" } }
                        }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/flat": {
                  "get": {
                    "parameters": [
                      {
                        "name": "X-Flat",
                        "in": "header",
                        "style": "simple",
                        "explode": false,
                        "schema": {
                          "type": "object",
                          "properties": { "from": { "type": "string" }, "to": { "type": "string" } }
                        }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        Assert.Contains("IReadOnlyDictionary<string, string?>? xRange = null,", client);
        Assert.Contains(
            "\"X-Range\", string.Join(\",\", xRange.Select(static xRangeEntry => " +
            "xRangeEntry.Key + \"=\" + xRangeEntry.Value))",
            client);
        Assert.Contains(
            "\"X-Flat\", string.Join(\",\", xFlat.SelectMany(static xFlatEntry => new[] " +
            "{ xFlatEntry.Key, xFlatEntry.Value ?? string.Empty }))",
            client);
    }

    [Fact]
    public void Emit_WritesAHeaderListAsOneValueInEitherExplodeMode()
    {
        var client = EmitClient(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "Documents", "version": "1.0" },
              "paths": {
                "/spread": {
                  "get": {
                    "parameters": [
                      {
                        "name": "X-Ids",
                        "in": "header",
                        "explode": true,
                        "schema": { "type": "array", "items": { "type": "string" } }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/joined": {
                  "get": {
                    "parameters": [
                      {
                        "name": "X-Tags",
                        "in": "header",
                        "style": "simple",
                        "explode": false,
                        "schema": { "type": "array", "items": { "type": "string" } }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """);

        // A header's simple style is comma-joined whether or not it is exploded.
        Assert.Contains("""request.Headers.TryAddWithoutValidation("X-Ids", string.Join(",", xIds));""", client);
        Assert.Contains("""request.Headers.TryAddWithoutValidation("X-Tags", string.Join(",", xTags));""", client);
    }

    [Fact]
    public void Analyze_AllowsBooleanSchemasIn31And32()
    {
        foreach (var version in new[] { "3.1.0", "3.2.1" })
        {
            var report = SpecLint.Analyze(Parse(
                $$"""
                {
                  "openapi": "{{version}}",
                  "info": { "title": "X", "version": "1" },
                  "servers": [{ "url": "https://example.test/v1" }],
                  "paths": {},
                  "components": {
                    "schemas": {
                      "Anything": true,
                      "Document": {
                        "type": "object",
                        "properties": {
                          "anything": true,
                          "list": { "type": "array", "items": true },
                          "composed": { "allOf": [true] }
                        }
                      }
                    }
                  }
                }
                """));

            Assert.Empty(report.Findings);
        }
    }

    [Fact]
    public void Analyze_AcceptsARelativeServerAgainstAnAbsoluteSelf()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "$self": "https://api.example.com/v1/openapi.json",
              "servers": [{ "url": "../v2" }],
              "paths": {},
              "components": { "schemas": {} }
            }
            """));

        Assert.DoesNotContain(report.Findings, finding => finding.Message.Contains("servers[0].url is relative"));
    }

    [Fact]
    public void Analyze_RejectsQueryAndQueryStringTogether()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "page", "in": "query", "schema": { "type": "integer" } },
                      {
                        "name": "filter",
                        "in": "querystring",
                        "content": { "application/x-www-form-urlencoded": { "schema": { "type": "object" } } }
                      }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Severity == LintSeverity.Error &&
                finding.Message.Contains("query and querystring parameters cannot be combined"));
    }

    [Fact]
    public void Analyze_RejectsQueryAndQueryStringSuppliedByRef()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "page", "in": "query", "schema": { "type": "integer" } },
                      { "$ref": "#/components/parameters/Filter" }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {},
                "parameters": {
                  "Filter": { "$ref": "#/components/parameters/RealFilter" },
                  "RealFilter": {
                    "name": "filter",
                    "in": "querystring",
                    "content": {
                      "application/x-www-form-urlencoded": { "schema": { "type": "object" } }
                    }
                  }
                }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Severity == LintSeverity.Error &&
                finding.Message.Contains("query and querystring parameters cannot be combined"));
    }

    [Fact]
    public void Analyze_FindsDuplicatesThroughARef()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "$ref": "#/components/parameters/Page" },
                      { "name": "page", "in": "query", "schema": { "type": "integer" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {},
                "parameters": {
                  "Page": { "name": "page", "in": "query", "schema": { "type": "integer" } }
                }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Severity == LintSeverity.Error &&
                finding.Message.Contains("duplicate query parameter 'page'"));
    }

    [Fact]
    public void Analyze_LeavesAnExternalParameterRefAlone()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [{ "$ref": "other.yaml#/components/parameters/Page" }],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.DoesNotContain(report.Findings, finding => finding.Severity == LintSeverity.Error);
    }

    [Fact]
    public void Analyze_ChecksAReferencedParameterItself()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x/{id}": {
                  "get": {
                    "parameters": [{ "$ref": "#/components/parameters/Id" }],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {},
                "parameters": {
                  "Id": { "name": "id", "in": "path", "schema": { "type": "string" } }
                }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Severity == LintSeverity.Error &&
                finding.Message.Contains("path parameter 'id' must be required"));
    }

    [Fact]
    public void Analyze_WarnsAboutSwaggerParameters()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "post": {
                    "parameters": [
                      { "name": "payload", "in": "body", "schema": { "type": "string" } },
                      { "name": "note", "in": "formData", "type": "string" },
                      { "$ref": "#/components/parameters/RefBody" }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {},
                "parameters": {
                  "RefBody": { "name": "other", "in": "body", "schema": { "type": "string" } }
                }
              }
            }
            """));

        Assert.DoesNotContain(report.Findings, finding => finding.Severity == LintSeverity.Error);
        Assert.Contains(
            report.Findings,
            finding => finding.Message.Contains("Swagger 2.0 'body' parameter 'payload' is ignored"));
        Assert.Contains(
            report.Findings,
            finding => finding.Message.Contains("Swagger 2.0 'formData' parameter 'note' is ignored"));
        Assert.Contains(
            report.Findings,
            finding => finding.Message.Contains("Swagger 2.0 'body' parameter 'other' is ignored"));
    }

    [Fact]
    public void Validate_AcceptsTheCheckedInSpec()
    {
        var path = Path.Combine(RepositoryRoot(), "specs", "YouTrack_2026.3.json");
        var findings = SpecSchemaValidator.Validate(SpecDocument.Load(path).Value);

        Assert.Empty(findings);
    }

    [Fact]
    public void Validate_SelectsTheSchemaForTheDocumentVersion()
    {
        const string webhooks =
            """
            {
              "openapi": "{0}",
              "info": { "title": "Hooks", "version": "1" },
              "paths": {},
              "webhooks": {
                "documentCreated": {
                  "post": {
                    "requestBody": { "content": { "application/json": { "schema": { "type": "object" } } } },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """;

        Assert.Empty(SpecSchemaValidator.Validate(Parse(webhooks.Replace("{0}", "3.2.1", StringComparison.Ordinal))));
        Assert.NotEmpty(SpecSchemaValidator.Validate(Parse(webhooks.Replace("{0}", "3.0.3", StringComparison.Ordinal))));
    }

    [Fact]
    public void Validate_ReportsAnInvalidDocumentAtItsLocation()
    {
        var findings = SpecSchemaValidator.Validate(Parse(
            """
            { "openapi": "3.2.1", "info": { "title": "X", "version": "1" }, "paths": { "documents": {} } }
            """));

        Assert.NotEmpty(findings);
        Assert.Contains(findings, finding => finding.Location.StartsWith("#", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ReportsOneFindingPerLocationWithoutBranchNoise()
    {
        var malformed = SpecSchemaValidator.Validate(Parse(
            """
            {
              "openapi": "3.0.1",
              "info": { "title": "Ping", "version": "1" },
              "paths": {
                "/ping": {
                  "get": {
                    "parameters": [ { "name": "q", "in": "query" } ],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """));

        var parameter = Assert.Single(malformed);
        Assert.Equal("#/paths/~1ping/get/parameters/0", parameter.Location);
        Assert.StartsWith("oneOf: ", parameter.Message);

        var duplicated = SpecSchemaValidator.Validate(Parse(
            """
            {
              "openapi": "3.0.1",
              "info": { "title": "Things", "version": "1" },
              "paths": {
                "/things": {
                  "get": {
                    "parameters": [
                      { "name": "page", "in": "query", "schema": { "type": "integer" } },
                      { "name": "page", "in": "query", "schema": { "type": "integer" } }
                    ],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "id": { "type": "string" } } }
                }
              }
            }
            """));

        var duplicate = Assert.Single(duplicated);
        Assert.Equal("#/paths/~1things/get/parameters", duplicate.Location);
        Assert.StartsWith("uniqueItems: ", duplicate.Message);
        Assert.DoesNotContain(duplicated, finding => finding.Location.Contains("/components/schemas/A", StringComparison.Ordinal));
    }

    [Fact]
    public void SpecDocument_ReportsBothRepresentationsWhenNeitherParses()
    {
        var result = SpecDocument.TryParse("{ not json");

        Assert.True(result.Failed);
        Assert.Contains("neither valid JSON nor valid YAML", result.Failure.Message);
    }

    [Fact]
    public void SpecDocument_ResolvesYaml12CoreScalars()
    {
        var document = SpecDocument.Parse(
            """
            hex: 0x10
            octal: 0o10
            negative: -0x10
            float: 1.5
            quoted: "1.0"
            truth: TRUE
            nothing: ~
            """);

        Assert.Equal(16L, document["hex"]!.GetValue<long>());
        Assert.Equal(8L, document["octal"]!.GetValue<long>());
        Assert.Equal(-16L, document["negative"]!.GetValue<long>());
        Assert.Equal(1.5, document["float"]!.GetValue<double>());
        Assert.Equal("1.0", document["quoted"]!.GetValue<string>());
        Assert.True(document["truth"]!.GetValue<bool>());
        Assert.Null(document["nothing"]);
    }

    [Fact]
    public void SpecDocument_KeepsACombinedCaseNullSpellingAsAString()
    {
        var document = SpecDocument.Parse("mixed: nUlL\ncore: NULL\n");

        Assert.Equal("nUlL", document["mixed"]!.GetValue<string>());
        Assert.Null(document["core"]);
    }

    [Theory]
    [InlineData("openapi", "2.0")]
    [InlineData("swagger", "3.1")]
    [InlineData("openapi", "3")]
    public void SpecDocument_NamesAVersionTypedAsANumber(string key, string version)
    {
        var document = SpecDocument.Parse($"{key}: {version}\n");

        Assert.Equal(version, SpecDocument.VersionText(document[key]));
    }

    [Fact]
    public void SpecDocument_HonorsExplicitYamlTags()
    {
        var document = SpecDocument.Parse(
            """
            text: !!str 200
            integer: !!int "0x10"
            real: !!float "1.5"
            yes: !!bool TRUE
            off: !!bool False
            nothing: !!null
            tilde: !!null ~
            """);

        Assert.Equal("200", document["text"]!.GetValue<string>());
        Assert.Equal(16L, document["integer"]!.GetValue<long>());
        Assert.Equal(1.5, document["real"]!.GetValue<double>());
        Assert.True(document["yes"]!.GetValue<bool>());
        Assert.False(document["off"]!.GetValue<bool>());
        Assert.Null(document["nothing"]);
        Assert.Null(document["tilde"]);
    }

    [Theory]
    [InlineData("int", "abc")]
    [InlineData("int", "1.5")]
    [InlineData("float", "x")]
    [InlineData("bool", "no")]
    [InlineData("bool", "tRuE")]
    [InlineData("null", "nothing")]
    public void SpecDocument_RejectsAnExplicitTagWhoseValueDoesNotFit(string tag, string value)
    {
        var result = SpecDocument.TryParse($"example: !!{tag} {value}\n");

        Assert.True(result.Failed);
        Assert.Contains("not valid YAML", result.Failure.Message);
        Assert.Contains($"!!{tag} tag does not accept the value '{value}'", result.Failure.Message);
    }

    [Fact]
    public void SpecDocument_RejectsDuplicateYamlKeys()
    {
        var result = SpecDocument.TryParse("openapi: 3.2.1\nopenapi: 3.2.1\n");

        Assert.True(result.Failed);
        Assert.Contains("Duplicate", result.Failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SpecDocument_ReportsTheLineOfAYamlDocumentItCannotRead()
    {
        var result = SpecDocument.TryParse("example: |+\n" + new string(' ', 12) + "\nnext: 1\n");

        Assert.True(result.Failed);
        Assert.Contains("not valid YAML at line 3, column 1", result.Failure.Message);
    }

    private const string OperationsDocument =
        """
        {
          "openapi": "3.2.1",
          "info": { "title": "Documents", "version": "1.0" },
          "paths": {
            "/documents": {
              "get": {
                "responses": { "204": { "description": "done" } }
              },
              "query": {
                "requestBody": {
                  "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Filter" } } }
                },
                "responses": { "204": { "description": "done" } }
              },
              "additionalOperations": {
                "COPY": {
                  "requestBody": {
                    "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Filter" } } }
                  },
                  "responses": { "204": { "description": "done" } }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Filter": { "type": "object", "properties": { "q": { "type": "string" } } }
            }
          }
        }
        """;

    /// <summary>The plan an emitter takes, built the way a run builds it.</summary>
    private static DocumentPlan Plan(Spec spec) => DocumentPlan.From(spec);

    private static Spec LoadJson(string json) => Load(json, "openapi.json");

    private static Spec LoadYaml(string yaml) => Load(yaml, "openapi.yaml");

    private static Spec Load(string text, string fileName)
    {
        var directory = Scratch();
        try
        {
            var path = Path.Combine(directory, fileName);
            File.WriteAllText(path, text);
            return SpecLoader.Load(path).Value;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string EmitClient(string json) => EmitClient(LoadJson(json));

    private static string EmitClient(Spec spec)
    {
        var names = OperationNaming.Assign(spec.Operations);
        var directory = Scratch();
        try
        {
            Emitted.Write(new ApiSurfaceEmitter(directory).Emit());
            Emitted.Write(new ClientEmitter(Plan(spec), directory, names).Emit());
            return string.Join(
                Environment.NewLine,
                Directory.GetFiles(directory, "*Client.cs", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .Select(File.ReadAllText));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The parameter records a document's grouped operations write, in file order.</summary>
    private static string EmitParameters(Spec spec)
    {
        var directory = Scratch();
        try
        {
            Emitted.Write(ParameterGroup.Emit(
                Plan(spec),
                directory,
                OperationNaming.Assign(spec.Operations),
                CodeGenSettings.Default).Sources);
            return string.Join(
                Environment.NewLine,
                Directory.GetFiles(directory, "*Parameters.cs", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .Select(File.ReadAllText));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static JsonObject Parse(string json) => JsonNode.Parse(json)!.AsObject();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
            !File.Exists(Path.Combine(directory.FullName, "YouTrack.DotNet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("the repository root was not found.");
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
