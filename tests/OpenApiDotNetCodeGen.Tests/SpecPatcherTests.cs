using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the refresh mode: patching, rendering and file naming.</summary>
public sealed class SpecPatcherTests
{
    [Fact]
    public void Patch_AddsTheDiscriminatorPropertyToRequired()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Base": {
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "id": { "type": "string" } }
                  }
                }
              }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(1, counts.DiscriminatorsFixed);
        var schema = document["components"]!["schemas"]!["Base"]!.AsObject();
        Assert.Equal("""["$type"]""", schema["required"]!.ToJsonString());
        Assert.Equal("string", schema["properties"]!["$type"]!["type"]!.GetValue<string>());
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_LeavesAPropertiesContainerOfTheWrongShapeAsWritten()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Base": {
                    "discriminator": { "propertyName": "$type" },
                    "properties": []
                  }
                }
              }
            }
            """)!.AsObject();

        var warnings = new List<string>();
        var counts = SpecPatcher.Patch(document, warnings);

        Assert.Equal(0, counts.DiscriminatorsFixed);
        var schema = document["components"]!["schemas"]!["Base"]!.AsObject();
        Assert.Equal("[]", schema["properties"]!.ToJsonString());
        Assert.False(schema.ContainsKey("required"));
        Assert.Contains("Base: properties is not an object; discriminator left as written", warnings);

        // The scan still names the miss the patch declined; lint refuses this document before the patch.
        Assert.Single(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_LeavesARequiredContainerOfTheWrongShapeAsWritten()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Base": {
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "name": { "type": "string" } },
                    "required": "name"
                  }
                }
              }
            }
            """)!.AsObject();

        var warnings = new List<string>();
        var counts = SpecPatcher.Patch(document, warnings);

        Assert.Equal(0, counts.DiscriminatorsFixed);
        var schema = document["components"]!["schemas"]!["Base"]!.AsObject();
        Assert.Equal("\"name\"", schema["required"]!.ToJsonString());
        Assert.Equal("""{"name":{"type":"string"}}""", schema["properties"]!.ToJsonString());
        Assert.Contains("Base: required is not an array; discriminator left as written", warnings);

        // The scan still names the miss the patch declined; lint refuses this document before the patch.
        Assert.Single(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void FindProblems_NamesEveryShapePatchRepairs()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": [ { "apiToken": [ "perm-abc123", "read" ] } ],
              "components": {
                "schemas": {
                  "Base": {
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "id": { "type": "string" } }
                  },
                  "Child": {
                    "$ref": "#/components/schemas/Base",
                    "description": "a $ref with a sibling"
                  }
                }
              }
            }
            """)!.AsObject();

        var before = SpecPatcher.FindProblems(document, "^perm-");

        Assert.Equal(3, before.Count);
        Assert.Contains("credential still present at /security -> apiToken", before);
        Assert.Contains("Base: '$type' missing from required", before);
        Assert.Contains("$ref with siblings at /components/schemas/Child", before);

        var counts = SpecPatcher.Patch(document, new List<string>(), "^perm-");

        Assert.Equal(1, counts.CredentialsRemoved);
        Assert.Equal(1, counts.DiscriminatorsFixed);
        Assert.Equal(1, counts.RefSiblingsWrapped);
        Assert.Empty(SpecPatcher.FindProblems(document, "^perm-"));
    }

    [Fact]
    public void FindProblems_NamesASecurityValueWrittenAsAnObject()
    {
        var document = JsonNode.Parse(
            """
            { "security": { "apiToken": [ "read" ] }, "components": { "schemas": {} } }
            """)!.AsObject();

        Assert.Contains("security written as an object at /security", SpecPatcher.FindProblems(document));

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(1, counts.SecurityFixed);
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void FindProblems_NamesAScopeListWrittenAsOneString()
    {
        var document = JsonNode.Parse(
            """
            { "security": [ { "apiToken": "read" } ], "components": { "schemas": {} } }
            """)!.AsObject();

        Assert.Contains(
            "scope list written as a string at /security[0]/apiToken",
            SpecPatcher.FindProblems(document));

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(1, counts.SecurityFixed);
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_RemovesTheScopesTheCallersPatternNames()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": [ { "apiToken": [ "secret-abc123", "read" ] } ],
              "components": { "schemas": {} }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>(), "^secret-");

        Assert.Equal(1, counts.CredentialsRemoved);
        Assert.Equal(1, counts.SecurityFixed);
        Assert.Equal("""{"apiToken":["read"]}""", document["security"]![0]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document, "^secret-"));
    }

    [Fact]
    public void Patch_RemovesBothTokenSpellingsTheDocumentedPatternNames()
    {
        const string json =
            """
            {
              "security": [ { "permanentToken": [ "perm:YWRtaW4", "perm-ZZZ", "role=admin", "read" ] } ],
              "components": { "schemas": {} }
            }
            """;

        // The pattern the READMEs and docs/wiki/Regenerating.md give: a token is written perm:... or
        // perm-..., and the padding it may carry is not a reliable second half.
        const string documented = "^perm[-:]|=";

        var document = JsonNode.Parse(json)!.AsObject();
        var counts = SpecPatcher.Patch(document, new List<string>(), documented);

        Assert.Equal(3, counts.CredentialsRemoved);
        Assert.Equal(1, counts.SecurityFixed);
        Assert.Equal("""{"permanentToken":["read"]}""", document["security"]![0]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document, documented));

        // The pattern the documentation gave before GAP-53 named only the hyphen, so it kept the
        // token an export carries unless its base64 padding happened to supply the '='.
        var narrower = JsonNode.Parse(json)!.AsObject();
        var narrowerCounts = SpecPatcher.Patch(narrower, new List<string>(), "^perm-|=");

        Assert.Equal(2, narrowerCounts.CredentialsRemoved);
        Assert.Equal(
            """{"permanentToken":["perm:YWRtaW4","read"]}""",
            narrower["security"]![0]!.ToJsonString());
    }

    [Fact]
    public void Patch_KeepsEveryScopeWhenNoPatternIsGiven()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": [ { "apiToken": [ "secret-abc123", "read" ] } ],
              "components": { "schemas": {} }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(0, counts.CredentialsRemoved);
        Assert.Equal("""{"apiToken":["secret-abc123","read"]}""", document["security"]![0]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_WrapsASingleRequirementWrittenWithoutTheArray()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": { "permanentToken": [ "perm-abc123", "read" ] },
              "components": { "schemas": {} }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>(), "^perm-");

        Assert.Equal(2, counts.SecurityFixed);
        Assert.Equal(1, counts.CredentialsRemoved);
        Assert.Equal("""[{"permanentToken":["read"]}]""", document["security"]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document, "^perm-"));
    }

    [Fact]
    public void FindProblems_ReportsACredentialInASecurityBlockThatIsNotAnArray()
    {
        var document = JsonNode.Parse(
            """
            {
              "paths": {
                "/docs": {
                  "get": { "security": { "permanentToken": [ "perm-abc123" ] } }
                }
              }
            }
            """)!.AsObject();

        var problems = SpecPatcher.FindProblems(document, "^perm-");

        Assert.Contains(
            "credential still present at /paths//docs/get/security -> permanentToken",
            problems);
        Assert.Contains(
            "security written as an object at /paths//docs/get/security",
            problems);
    }

    [Fact]
    public void Patch_LeavesASecurityValueThatNamesNoScopesAlone()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": "perm-abc123",
              "components": { "schemas": {} }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>(), "^perm-");

        Assert.Equal(0, counts.SecurityFixed);
        Assert.Equal(0, counts.CredentialsRemoved);
        Assert.Equal("\"perm-abc123\"", document["security"]!.ToJsonString());
    }

    [Fact]
    public void Patch_KeepsAScopeThatIsNotAStringAndCountsOnlyTheCredential()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": [ { "permanentToken": [ 5, null, "secret-abc123", "read" ] } ],
              "components": { "schemas": {} }
            }
            """)!.AsObject();
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings, "^secret-");

        Assert.Equal(1, counts.CredentialsRemoved);
        Assert.Equal(1, counts.SecurityFixed);
        Assert.Equal(
            """{"permanentToken":[5,null,"read"]}""",
            document["security"]![0]!.ToJsonString());
        Assert.Equal(
            "/security[0]/permanentToken: a scope entry is not a string; left as written",
            Assert.Single(warnings));
        Assert.Empty(SpecPatcher.FindProblems(document, "^secret-"));
    }

    [Fact]
    public void Patch_WrapsAScopeListWrittenAsOneString()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": [ { "basic": "read", "permanentToken": "perm:YWRtaW4" } ],
              "components": { "schemas": {} }
            }
            """)!.AsObject();

        var problems = SpecPatcher.FindProblems(document, "^perm[-:]");

        Assert.Contains("credential still present at /security -> permanentToken", problems);
        Assert.Contains("scope list written as a string at /security[0]/basic", problems);
        Assert.Contains("scope list written as a string at /security[0]/permanentToken", problems);

        var counts = SpecPatcher.Patch(document, new List<string>(), "^perm[-:]");

        Assert.Equal(3, counts.SecurityFixed);
        Assert.Equal(1, counts.CredentialsRemoved);
        Assert.Equal(
            """{"basic":["read"],"permanentToken":[]}""",
            document["security"]![0]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document, "^perm[-:]"));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("{}")]
    public void Patch_LeavesAScopeListThatIsNeitherAnArrayNorAStringAsWritten(string list)
    {
        var document = JsonNode.Parse(
            $$"""
            {
              "security": [ { "basic": {{list}} } ]
            }
            """)!.AsObject();
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings);

        Assert.Equal(0, counts.CredentialsRemoved);
        Assert.Equal(0, counts.SecurityFixed);
        Assert.Equal($$"""{"basic":{{list}}}""", document["security"]![0]!.ToJsonString());
        Assert.Equal(
            "/security[0]/basic: a scope list is neither an array nor a string; left as written",
            Assert.Single(warnings));
        Assert.Empty(SpecPatcher.FindProblems(document));
        Assert.Equal(new SpecPatcher.PatchCounts(0, 0, 0, 0), SpecPatcher.Patch(document, new List<string>()));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void Patch_LeavesEveryScopeEntryThatIsNotAStringAsWritten(string entry)
    {
        var document = JsonNode.Parse(
            $$"""
            {
              "paths": {
                "/pets": {
                  "get": { "security": [ { "oauth": [ {{entry}}, "read" ] } ] }
                }
              }
            }
            """)!.AsObject();
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings);

        Assert.Equal(0, counts.CredentialsRemoved);
        Assert.Equal(0, counts.SecurityFixed);
        Assert.Equal(
            $$"""{"oauth":[{{entry}},"read"]}""",
            document["paths"]!["/pets"]!["get"]!["security"]![0]!.ToJsonString());
        Assert.Equal(
            "/paths//pets/get/security[0]/oauth: a scope entry is not a string; left as written",
            Assert.Single(warnings));
        Assert.Equal(new SpecPatcher.PatchCounts(0, 0, 0, 0), SpecPatcher.Patch(document, new List<string>()));
    }

    [Fact]
    public void Patch_LeavesASecurityShapedPayloadAsWritten()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": [ { "permanentToken": [ "perm-abc123", "read" ] } ],
              "paths": {
                "/docs": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": {
                          "application/json": {
                            "examples": {
                              "one": { "value": { "security": [ { "oauth": [ "=y" ] } ] } }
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
                  "Annotated": {
                    "type": "object",
                    "example": { "security": [ { "permanentToken": [ "perm-abc123" ] } ] },
                    "default": { "security": [ { "oauth": [ "=y" ] } ] }
                  }
                }
              }
            }
            """)!.AsObject();
        var warnings = new List<string>();

        Assert.Equal(
            "credential still present at /security -> permanentToken",
            Assert.Single(SpecPatcher.FindProblems(document, "^[=p]")));

        var counts = SpecPatcher.Patch(document, warnings, "^[=p]");

        Assert.Equal(1, counts.CredentialsRemoved);
        Assert.Equal(1, counts.SecurityFixed);
        Assert.Equal("""[{"permanentToken":["read"]}]""", document["security"]!.ToJsonString());
        Assert.Equal(
            """{"security":[{"permanentToken":["perm-abc123"]}]}""",
            document["components"]!["schemas"]!["Annotated"]!["example"]!.ToJsonString());
        Assert.Equal(
            """{"security":[{"oauth":["=y"]}]}""",
            document["components"]!["schemas"]!["Annotated"]!["default"]!.ToJsonString());
        Assert.Equal(
            """{"one":{"value":{"security":[{"oauth":["=y"]}]}}}""",
            document["paths"]!["/docs"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["examples"]!
                .ToJsonString());
        Assert.Empty(warnings);
        Assert.Empty(SpecPatcher.FindProblems(document, "^[=p]"));
        Assert.Equal(new SpecPatcher.PatchCounts(0, 0, 0, 0), SpecPatcher.Patch(document, new List<string>()));
    }

    [Theory]
    [InlineData("example", """{ "security": [ { "oauth": [ "secret-abc123" ] } ] }""")]
    [InlineData("examples", """{ "one": { "value": { "security": [ { "oauth": [ "secret-abc123" ] } ] } } }""")]
    [InlineData("default", """{ "security": [ { "oauth": [ "secret-abc123" ] } ] }""")]
    [InlineData("enum", """[ { "security": [ { "oauth": [ "secret-abc123" ] } ] } ]""")]
    [InlineData("const", """{ "security": [ { "oauth": [ "secret-abc123" ] } ] }""")]
    public void Patch_LeavesEverySecurityShapedPayloadAsWritten(string key, string payload)
    {
        var document = JsonNode.Parse(
            $$"""
            {
              "components": {
                "schemas": {
                  "Annotated": { "type": "object", "{{key}}": {{payload}} }
                }
              }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>(), "^secret-");

        Assert.Equal(0, counts.CredentialsRemoved);
        Assert.Equal(0, counts.SecurityFixed);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse(payload),
            document["components"]!["schemas"]!["Annotated"]![key]));
        Assert.Empty(SpecPatcher.FindProblems(document, "^secret-"));
    }

    [Fact]
    public void Patch_LeavesASchemaAndAPropertyNamedSecurityAlone()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "security": {
                    "type": "object",
                    "properties": { "note": { "type": "string" } }
                  },
                  "Doc": {
                    "type": "object",
                    "properties": { "security": { "type": "string" } }
                  }
                }
              }
            }
            """)!.AsObject();
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings, "^[=p]");

        Assert.Equal(new SpecPatcher.PatchCounts(0, 0, 0, 0), counts);
        Assert.Empty(warnings);
        Assert.Equal(
            """{"type":"object","properties":{"note":{"type":"string"}}}""",
            document["components"]!["schemas"]!["security"]!.ToJsonString());
        Assert.Equal(
            """{"type":"object","properties":{"security":{"type":"string"}}}""",
            document["components"]!["schemas"]!["Doc"]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document, "^[=p]"));
    }

    [Theory]
    [InlineData("securitySchemes", """{ "type": "http", "scheme": "bearer" }""")]
    [InlineData("parameters", """{ "name": "x-trace", "in": "query", "schema": { "type": "string" } }""")]
    [InlineData("headers", """{ "schema": { "type": "string" } }""")]
    [InlineData("responses", """{ "description": "not found" }""")]
    [InlineData("requestBodies", """{ "content": { "application/json": { "schema": { "type": "string" } } } }""")]
    [InlineData("links", """{ "operationId": "getThings" }""")]
    [InlineData("pathItems", """{ "get": { "responses": { "200": { "description": "ok" } } } }""")]
    public void Patch_LeavesAComponentNamedSecurityAlone(string folder, string component)
    {
        var document = JsonNode.Parse(
            $$"""
            {
              "components": {
                "{{folder}}": { "security": {{component}} }
              }
            }
            """)!.AsObject();
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings, "^[=p]");

        Assert.Equal(new SpecPatcher.PatchCounts(0, 0, 0, 0), counts);
        Assert.Empty(warnings);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse(component),
            document["components"]![folder]!["security"]));
        Assert.Empty(SpecPatcher.FindProblems(document, "^[=p]"));
    }

    [Fact]
    public void Patch_StillScrubsASecurityBlockInsideACallbackNamedSecurity()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "callbacks": {
                  "security": {
                    "{$request.body#/url}": {
                      "post": {
                        "security": [ { "oauth": [ "=secret" ] } ],
                        "responses": { "200": { "description": "ok" } }
                      }
                    }
                  }
                }
              },
              "webhooks": {
                "security": {
                  "post": {
                    "security": [ { "oauth": [ "=secret" ] } ],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """)!.AsObject();
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings, "^=");

        Assert.Equal(2, counts.CredentialsRemoved);
        Assert.Equal(2, counts.SecurityFixed);
        Assert.Empty(warnings);
        Assert.Equal(
            """{"oauth":[]}""",
            document["components"]!["callbacks"]!["security"]!["{$request.body#/url}"]!["post"]!["security"]![0]!
                .ToJsonString());
        Assert.Equal(
            """{"oauth":[]}""",
            document["webhooks"]!["security"]!["post"]!["security"]![0]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document, "^="));
    }

    [Fact]
    public void Patch_WrapsRefSiblingsInAllOf()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Issue": {
                    "properties": {
                      "project": { "$ref": "#/components/schemas/Project", "nullable": true }
                    }
                  }
                }
              }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(1, counts.RefSiblingsWrapped);
        var property = document["components"]!["schemas"]!["Issue"]!["properties"]!["project"]!.AsObject();
        Assert.Equal(
            """{"allOf":[{"$ref":"#/components/schemas/Project"}],"nullable":true}""",
            property.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_KeepsTheReferenceBesideANonArrayAllOf()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Issue": {
                    "properties": {
                      "project": {
                        "$ref": "#/components/schemas/Project",
                        "allOf": "nonsense",
                        "nullable": true
                      }
                    }
                  }
                }
              }
            }
            """)!.AsObject();
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings);

        Assert.Equal(1, counts.RefSiblingsWrapped);
        Assert.Contains(warnings, warning => warning.Contains("non-array allOf", StringComparison.Ordinal));
        var property = document["components"]!["schemas"]!["Issue"]!["properties"]!["project"]!.AsObject();
        Assert.Equal(
            """{"allOf":[{"$ref":"#/components/schemas/Project"}],"nullable":true}""",
            property.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_LeavesARefShapedExampleUntouched()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Issue": {
                    "example": { "$ref": "#/components/schemas/Project", "note": "sample" },
                    "default": { "$ref": "#/components/schemas/Project" },
                    "properties": { "id": { "type": "string" } }
                  }
                }
              }
            }
            """)!.AsObject();
        var before = SpecDocumentWriter.Render(document, crlf: false);
        var warnings = new List<string>();

        var counts = SpecPatcher.Patch(document, warnings);

        Assert.Equal(new SpecPatcher.PatchCounts(0, 0, 0, 0), counts);
        Assert.Empty(warnings);
        Assert.Equal(before, SpecDocumentWriter.Render(document, crlf: false));
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_WrapsARefOnAPropertyNamedExample()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Issue": {
                    "properties": {
                      "example": { "$ref": "#/components/schemas/Project", "description": "sample" }
                    }
                  }
                }
              }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(1, counts.RefSiblingsWrapped);
        var property = document["components"]!["schemas"]!["Issue"]!["properties"]!["example"]!.AsObject();
        Assert.Equal(
            """{"allOf":[{"$ref":"#/components/schemas/Project"}],"description":"sample"}""",
            property.ToJsonString());
    }

    [Fact]
    public void Patch_IsIdempotent()
    {
        var document = JsonNode.Parse(
            """
            {
              "security": [ { "permanentToken": [ "perm-abc123" ] } ],
              "components": {
                "schemas": {
                  "Base": {
                    "discriminator": { "propertyName": "$type" },
                    "properties": { "id": { "type": "string" } }
                  },
                  "Issue": {
                    "properties": { "project": { "$ref": "#/components/schemas/Base" } }
                  }
                }
              }
            }
            """)!.AsObject();

        SpecPatcher.Patch(document, new List<string>());
        var first = SpecDocumentWriter.Render(document, crlf: false);

        var second = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(new SpecPatcher.PatchCounts(0, 0, 0, 0), second);
        Assert.Equal(first, SpecDocumentWriter.Render(document, crlf: false));
    }

    [Fact]
    public void Render_UsesTwoSpaceIndentAndCrlf()
    {
        var document = JsonNode.Parse(
            """{"a":[1],"b":{},"c":[],"d":null,"e":"x\ny"}""")!.AsObject();

        var text = SpecDocumentWriter.Render(document, crlf: true);

        Assert.Equal(
            "{\r\n  \"a\": [\r\n    1\r\n  ],\r\n  \"b\": {},\r\n  \"c\": [],\r\n  \"d\": null,\r\n  \"e\": \"x\\ny\"\r\n}\r\n",
            text);
    }

    [Fact]
    public void WriteAtomic_DropsTheTemporaryCopyWhenTheDestinationCannotBeReplaced()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "youtrack-generator-tests",
            Guid.NewGuid().ToString("N"));
        var destination = Path.Combine(root, "Probe_2026.3.json");
        Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(destination, "kept.txt"), "previous spec");

        try
        {
            var failure = Record.Exception(() => RefreshService.WriteAtomic(destination, "new spec"));

            Assert.IsAssignableFrom<SystemException>(failure);
            Assert.Equal("previous spec", File.ReadAllText(Path.Combine(destination, "kept.txt")));
            Assert.Empty(Directory.GetFiles(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Failed_NamesTheFileAWriteCouldNotReplace()
    {
        var destination = Path.Combine("specs", "Probe_2026.3.json");

        var result = RefreshService.Failed(
            RefreshStage.Write,
            new UnauthorizedAccessException("Access to the path is denied."),
            destination,
            new PatchSummary(0, 0, 0, 0),
            [],
            []);

        Assert.Equal(RefreshStatus.Failed, result.Status);
        Assert.Equal(RefreshStage.Write, result.Stage);
        var failure = Assert.IsType<RefreshFailure.Write>(result.Failure);
        Assert.Equal(destination, failure.Destination);
        Assert.Equal("Access to the path is denied.", failure.Reason);
        Assert.Null(result.Destination);
    }

    [Fact]
    public void Failed_KeepsTheLintFindingsAndRepairsTheRunHadGathered()
    {
        var destination = Path.Combine("specs", "Probe_2026.3.json");
        var finding = new LintFinding(LintSeverity.Warning, "servers[0].url is a template");

        var result = RefreshService.Failed(
            RefreshStage.Scan,
            new NullReferenceException("Object reference not set to an instance of an object."),
            destination,
            new PatchSummary(1, 2, 3, 4),
            ["left alone"],
            [finding]);

        Assert.Equal(RefreshStage.Scan, result.Stage);
        Assert.IsType<CodeGenFailure.Unhandled>(result.Failure);
        Assert.Equal("Object reference not set to an instance of an object.", result.Failure!.Message);
        Assert.Equal(new PatchSummary(1, 2, 3, 4), result.Patch);
        Assert.Equal(new[] { "left alone" }, result.Warnings);
        Assert.Equal(new[] { finding }, result.LintFindings);
        Assert.Equal(destination, result.Destination);
    }

    [Fact]
    public void Failed_LeavesADownloadMessageAsTheExceptionWroteIt()
    {
        var result = RefreshService.Failed(
            RefreshStage.Download,
            new HttpRequestException("No such host is known. (no-such-host.invalid:80)"),
            null,
            new PatchSummary(0, 0, 0, 0),
            [],
            []);

        Assert.Equal(RefreshStage.Download, result.Stage);
        Assert.Equal(
            "No such host is known. (no-such-host.invalid:80)",
            result.Failure!.Message);
        Assert.Null(result.Destination);
    }

    [Fact]
    public void Download_SpellsTheStatusTheServerAnsweredWith()
    {
        var failure = new RefreshFailure.Download("https://youtrack.example/api", 404, "Not Found");

        Assert.Equal("GET https://youtrack.example/api failed: 404 Not Found", failure.Message);
    }

    [Fact]
    public void Patch_LeavesARefInsideAnExtensionAlone()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Issue": {
                    "type": "object",
                    "x-meta": { "$ref": "#/components/schemas/Issue", "note": "self" }
                  }
                }
              }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(0, counts.RefSiblingsWrapped);
        Assert.Equal(
            """{"$ref":"#/components/schemas/Issue","note":"self"}""",
            document["components"]!["schemas"]!["Issue"]!["x-meta"]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_StillWrapsARefBesideAPropertyNamedLikeAnExtension()
    {
        var document = JsonNode.Parse(
            """
            {
              "components": {
                "schemas": {
                  "Issue": { "type": "object" },
                  "Event": {
                    "type": "object",
                    "properties": {
                      "x-legacy": { "$ref": "#/components/schemas/Issue", "description": "Kept." }
                    }
                  }
                }
              }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>());

        Assert.Equal(1, counts.RefSiblingsWrapped);
        Assert.Equal(
            """{"allOf":[{"$ref":"#/components/schemas/Issue"}],"description":"Kept."}""",
            document["components"]!["schemas"]!["Event"]!["properties"]!["x-legacy"]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document));
    }

    [Fact]
    public void Patch_StillRedactsAScopeInsideAnExtension()
    {
        var document = JsonNode.Parse(
            """
            {
              "x-auth": { "security": [ { "apiToken": [ "secret-abc123", "read" ] } ] },
              "components": { "schemas": {} }
            }
            """)!.AsObject();

        var counts = SpecPatcher.Patch(document, new List<string>(), "^secret-");

        Assert.Equal(1, counts.CredentialsRemoved);
        Assert.Equal("""{"apiToken":["read"]}""", document["x-auth"]!["security"]![0]!.ToJsonString());
        Assert.Empty(SpecPatcher.FindProblems(document, "^secret-"));
    }

    [Fact]
    public void FileName_UsesPlatformAndApiVersion()
    {
        var document = JsonNode.Parse(
            """{"info":{"title":"YouTrack REST API","version":"2026.3"}}""")!.AsObject();

        Assert.Equal("YouTrack_2026.3.json", RefreshService.FileName(document).Value);
    }

    [Fact]
    public void FileName_DropsCharactersWindowsReservesAndUnixAllows()
    {
        var document = JsonNode.Parse(
            """{"info":{"title":"You:Track/API 2","version":"2026.3/beta"}}""")!.AsObject();

        Assert.Equal("YouTrackAPI_2026.3beta.json", RefreshService.FileName(document).Value);
    }

    [Theory]
    [InlineData(':')]
    [InlineData('*')]
    [InlineData('?')]
    [InlineData('"')]
    [InlineData('<')]
    [InlineData('>')]
    [InlineData('|')]
    [InlineData('\\')]
    [InlineData('/')]
    [InlineData('\u0001')]
    public void FileName_RemovesEveryCharacterAFixedRuleReserves(char reserved)
    {
        var document = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = $"a{reserved}b",
                ["version"] = "1",
            },
        };

        Assert.Equal("ab_1.json", RefreshService.FileName(document).Value);
    }

    [Fact]
    public void FileName_ReportsADocumentWithNoInfoBlock()
    {
        var document = JsonNode.Parse("""{}""")!.AsObject();

        var result = RefreshService.FileName(document);

        Assert.True(result.Failed);
        Assert.IsType<ExportFailure.NoInfoBlock>(result.Failure);
        Assert.Equal("the document has no info block.", result.Failure!.Message);
    }

    [Fact]
    public void FileName_ReportsAnInfoBlockWithNoVersion()
    {
        var document = JsonNode.Parse("""{"info":{"title":"YouTrack REST API"}}""")!.AsObject();

        var result = RefreshService.FileName(document);

        Assert.IsType<ExportFailure.NoVersion>(result.Failure);
        Assert.Equal("the document has no info.version.", result.Failure!.Message);
    }

    [Fact]
    public void FileName_ReportsAnInfoBlockWithNoTitle()
    {
        var document = JsonNode.Parse("""{"info":{"version":"2026.3"}}""")!.AsObject();

        var result = RefreshService.FileName(document);

        Assert.IsType<ExportFailure.NoTitle>(result.Failure);
        Assert.Equal("the document has no info.title to name the spec after.", result.Failure!.Message);
    }

    [Fact]
    public void FileName_ReportsATitleNoFileCanBeNamedAfter()
    {
        var document = JsonNode.Parse("""{"info":{"title":"::","version":"1"}}""")!.AsObject();

        var result = RefreshService.FileName(document);

        var failure = Assert.IsType<ExportFailure.UnusableName>(result.Failure);
        Assert.Equal("::", failure.Value);
        Assert.Equal("'::' cannot be used in a file name.", failure.Message);
    }

    [Fact]
    public void Parse_ReportsAResponseThatIsNotAJsonObject()
    {
        var result = RefreshService.Parse("[]"u8.ToArray());

        Assert.True(result.Failed);
        Assert.Equal("the response is not a JSON object.", result.Failure!.Message);
    }

    [Fact]
    public void Stopped_PhrasesANameFailureAsTheRunReportsIt()
    {
        var result = RefreshService.Stopped(
            RefreshStage.Name,
            new ExportFailure.NoVersion(),
            null,
            new PatchSummary(0, 0, 0, 0),
            [],
            []);

        Assert.Equal(RefreshStatus.Failed, result.Status);
        Assert.Equal(RefreshStage.Name, result.Stage);
        var failure = Assert.IsType<ExportFailure.NoVersion>(result.Failure);
        Assert.Equal("the document has no info.version.", failure.Message);
        Assert.Null(result.Destination);
    }

    [Fact]
    public void NormalizeServer_ReplacesOnlyTheHost()
    {
        var document = JsonNode.Parse(
            """{"servers":[{"url":"https://internal.example:443/api"}]}""")!.AsObject();
        var warnings = new List<string>();

        Assert.True(RefreshService.NormalizeServer(document, warnings, "public.example"));

        Assert.Equal(
            "https://public.example:443/api",
            document["servers"]![0]!["url"]!.GetValue<string>());
        Assert.Empty(warnings);
    }

    [Fact]
    public void NormalizeServer_LeavesADocumentWithoutAServerUntouched()
    {
        var document = JsonNode.Parse("""{"servers":[]}""")!.AsObject();
        var warnings = new List<string>();

        Assert.False(RefreshService.NormalizeServer(document, warnings, "public.example"));

        Assert.Empty(warnings);
    }

    [Fact]
    public void NormalizeServer_LeavesUserInformationAndWarns()
    {
        var document = JsonNode.Parse(
            """{"servers":[{"url":"https://user:secret@internal.example/api"}]}""")!.AsObject();
        var warnings = new List<string>();

        Assert.False(RefreshService.NormalizeServer(document, warnings, "public.example"));

        Assert.Equal(
            "https://user:secret@internal.example/api",
            document["servers"]![0]!["url"]!.GetValue<string>());
        Assert.Contains(warnings, warning => warning.Contains("user information"));
    }

    [Theory]
    [InlineData("ftp://internal.example/api")]
    [InlineData("https://{host}/api")]
    [InlineData("/api")]
    [InlineData("not a url")]
    public void NormalizeServer_WarnsWhenItCannotRewriteTheUrl(string url)
    {
        var document = JsonNode.Parse(
            $$"""{"servers":[{"url":"{{url}}"}]}""")!.AsObject();
        var warnings = new List<string>();

        Assert.False(RefreshService.NormalizeServer(document, warnings, "public.example"));

        Assert.Equal(url, document["servers"]![0]!["url"]!.GetValue<string>());
        Assert.Single(warnings);
    }

    [Fact]
    public void NormalizeServer_LeavesATemplateHostToItsVariableDefault()
    {
        var document = JsonNode.Parse(
            """
            {"servers":[{"url":"https://{host}:8443/api","variables":{"host":{"default":"internal.example"}}}]}
            """)!.AsObject();
        var warnings = new List<string>();

        Assert.False(RefreshService.NormalizeServer(document, warnings, "public.example"));

        Assert.Equal(
            "internal.example",
            document["servers"]![0]!["variables"]!["host"]!["default"]!.GetValue<string>());
        Assert.Contains(warnings, warning => warning.Contains("variables.<name>.default"));
    }
}