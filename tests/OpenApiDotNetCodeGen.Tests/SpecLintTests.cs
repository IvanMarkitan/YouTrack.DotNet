using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>Guards the lint pass: what blocks generation, what only warns, and what it repairs.</summary>
public sealed class SpecLintTests
{
    [Fact]
    public void Analyze_RejectsADocumentWithoutAVersion()
    {
        var report = SpecLint.Analyze(Parse("""{ "info": { "title": "X", "version": "1" } }"""));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains("missing 'openapi' version"));
    }

    [Fact]
    public void Analyze_RejectsSwagger2()
    {
        var report = SpecLint.Analyze(Parse("""{ "swagger": "2.0", "info": { "title": "X", "version": "1" } }"""));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains("Swagger 2.0"));
        Assert.Contains(report.Findings, finding => finding.Message.Contains("3.0.x, 3.1.x or 3.2.x"));
    }

    [Fact]
    public void Analyze_RejectsAnUnknownMajorVersion()
    {
        var report = SpecLint.Analyze(Parse("""{ "openapi": "4.0.0" }"""));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains("unsupported OpenAPI version '4.0.0'"));
    }

    [Fact]
    public void Analyze_NamesAVersionTypedAsANumber()
    {
        var swagger = SpecLint.Analyze(
            Parse("""{ "swagger": 2.0, "info": { "title": "X", "version": "1" } }"""));
        Assert.Contains(swagger.Findings, finding => finding.Message.Contains("Swagger 2.0"));

        var openapi = SpecLint.Analyze(Parse("""{ "openapi": 3.1 }"""));
        Assert.Contains(
            openapi.Findings,
            finding => finding.Message.Contains("unsupported OpenAPI version '3.1'"));

        var whole = SpecLint.Analyze(Parse("""{ "openapi": 3 }"""));
        Assert.Contains(
            whole.Findings,
            finding => finding.Message.Contains("unsupported OpenAPI version '3'"));
    }

    [Fact]
    public void Analyze_ReadsASupportedSchemaDialect()
    {
        foreach (var dialect in new[]
        {
            "https://json-schema.org/draft/2020-12/schema",
            "https://spec.openapis.org/oas/3.1/dialect/base",
            "https://spec.openapis.org/oas/3.2/dialect/2025-09-17",
            "https://spec.openapis.org/oas/3.1/dialect/base#",
        })
        {
            var document = Parse(
                $$"""
                {
                  "openapi": "3.1.0",
                  "jsonSchemaDialect": "{{dialect}}",
                  "info": { "title": "X", "version": "1" },
                  "servers": [{ "url": "https://example.test/v1" }],
                  "paths": {},
                  "components": { "schemas": { "A": { "type": "object", "properties": {} } } }
                }
                """);

            // The keyword is read: the URI the document declares is what the loader answers with.
            Assert.Equal(dialect.TrimEnd('#'), SpecDocument.SchemaDialect(document)!.TrimEnd('#'));
            Assert.True(SpecDocument.ImplementsSchemaDialect(dialect));

            var report = SpecLint.Analyze(document);
            Assert.Empty(report.Findings);
        }
    }

    [Fact]
    public void Analyze_ReportsAnUnimplementedSchemaDialectOnce()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "jsonSchemaDialect": "http://json-schema.org/draft-07/schema#",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "one": { "type": "string" } } },
                  "B": { "type": "object", "properties": { "two": { "type": "integer" } } }
                }
              }
            }
            """));

        // One finding at the document: the run continues under the vocabulary the loader has, and
        // says so once instead of typing every schema against a dialect it cannot read.
        var finding = Assert.Single(
            report.Findings,
            candidate => candidate.Message.StartsWith("jsonSchemaDialect", StringComparison.Ordinal));
        Assert.Equal(LintSeverity.Warning, finding.Severity);
        Assert.Contains("http://json-schema.org/draft-07/schema#", finding.Message);
        Assert.Contains("2020-12", finding.Message);
        Assert.Equal(0, report.ErrorCount);
    }

    [Fact]
    public void Analyze_RejectsASchemaDialectThatIsNotAString()
    {
        var report = SpecLint.Analyze(Parse(
            """{ "openapi": "3.1.0", "jsonSchemaDialect": { "uri": "x" } }"""));

        Assert.Contains(report.Findings, finding => finding.Message == "jsonSchemaDialect is not a string");
        Assert.Equal(1, report.ErrorCount);
    }

    [Fact]
    public void Analyze_ReportsADanglingRefOnce()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": {
                      "first": { "$ref": "#/components/schemas/Missing" },
                      "second": { "$ref": "#/components/schemas/Missing" }
                    }
                  }
                }
              }
            }
            """));

        var error = Assert.Single(report.Findings, finding => finding.Severity == LintSeverity.Error);
        Assert.Contains("#/components/schemas/Missing", error.Message);
    }

    [Fact]
    public void Analyze_AcceptsARefThatResolves()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "b": { "$ref": "#/components/schemas/B" } } },
                  "B": { "type": "object", "properties": {} }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ResolvesAPointerIntoAnArray()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/p": { "get": { "parameters": [
                  { "name": "q", "in": "query", "schema": { "type": "string" } }
                ] } },
                "/c": { "get": { "parameters": [
                  { "$ref": "#/paths/~1p/get/parameters/0" }
                ] } }
              },
              "components": { "schemas": { "Thing": { "type": "object", "properties": {} } } }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("#/paths/~1p/get/parameters/1")]
    [InlineData("#/paths/~1p/get/parameters/01")]
    [InlineData("#/paths/~1p/get/parameters/-")]
    [InlineData("#/paths/~1p/get/parameters/x")]
    [InlineData("#/paths/~1p/get/parameters/0/name/0")]
    public void Analyze_RejectsAPointerThatNamesNoArrayElement(string reference)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/p": { "get": { "parameters": [
                  { "name": "q", "in": "query", "schema": { "type": "string" } }
                ] } },
                "/c": { "get": { "parameters": [ { "$ref": "{{reference}}" } ] } }
              },
              "components": { "schemas": { "Thing": { "type": "object", "properties": {} } } }
            }
            """));

        var error = Assert.Single(report.Findings, finding => finding.Severity == LintSeverity.Error);
        Assert.Contains($"$ref '{reference}' does not resolve", error.Message);
    }

    [Fact]
    public void Analyze_WarnsAboutAnExternalRef()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": { "A": { "type": "object", "properties": { "b": { "$ref": "other.json#/B" } } } }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains("external $ref 'other.json#/B'"));
    }

    [Fact]
    public void Analyze_RejectsTwoSchemasThatMapToOneCSharpType()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Foo.Bar": { "type": "object", "properties": {} },
                  "Foo-Bar": { "type": "object", "properties": {} }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains("'FooBar'"));
    }

    [Fact]
    public void Analyze_WarnsAboutConstructsThatBecomeJsonElement()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": {
                      "one": { "oneOf": [{ "type": "string" }] },
                      "union": { "type": ["string", "integer"] }
                    }
                  }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.EndsWith("oneOf has no discriminated base, so the value is raw JSON", StringComparison.Ordinal));
        Assert.Contains(report.Findings, finding => finding.Message.Contains("type union [string, integer]"));
    }

    [Fact]
    public void Analyze_AcceptsHeaderAndCookieParameters()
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
                      { "name": "If-None-Match", "in": "header", "schema": { "type": "string" } },
                      { "name": "session", "in": "cookie", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.DoesNotContain(report.Findings, finding => finding.Message.Contains("is ignored"));
    }

    [Fact]
    public void Analyze_WarnsAboutTheHeadersTheTransportOwns()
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
                      { "name": "Authorization", "in": "header", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains("'Authorization' is ignored"));
    }

    [Theory]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[1],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x: parameter is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[{"name":"q","schema":{"type":"string"}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x: parameter 'q' has no 'in'")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[{"name":"q","in":"query-string","schema":{"type":"string"}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x: parameter 'q' has unsupported location 'query-string'")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x/{id}":{"get":{"parameters":[{"name":"id","in":"path","schema":{"type":"string"}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x/{id}: path parameter 'id' must be required")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[{"name":"q","in":"query","content":{"application/json":{"schema":{"type":"string"}}},"schema":{"type":"string"}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x: parameter 'q' has both 'content' and 'schema'")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[{"name":"q","in":"querystring","schema":{"type":"string"}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x: querystring parameter 'q' requires 'content'")]
    public void Analyze_ReportsParameterShapesThatWouldBreakTheLoader(string json, string expected)
    {
        var report = SpecLint.Analyze(Parse(json));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains(expected));
    }

    [Fact]
    public void Analyze_WarnsAboutTheParametersItWillNotSerialize()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "q", "in": "query" }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Single(report.Findings, finding => finding.Severity == LintSeverity.Warning);
        Assert.Contains(report.Findings, finding => finding.Message == "GET /x: parameter 'q' has neither 'schema' nor 'content'");
    }

    [Fact]
    public void Analyze_AcceptsADeepObjectQueryParameter()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "filter", "in": "query", "style": "deepObject", "schema": { "type": "object" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_WarnsAboutADeepObjectOutsideAQueryParameter()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "X-Filter", "in": "header", "style": "deepObject", "schema": { "type": "object" } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "GET /x: deepObject parameter 'X-Filter' is not serialized on a header parameter");
    }

    [Theory]
    [InlineData(
        "/docs/{id}",
        """{ "parameters": [{ "name": "other", "in": "path", "required": true, "schema": { "type": "string" } }], "get": { "responses": { "204": { "description": "d" } } } }""",
        "/docs/{id}: path parameter 'other' matches no placeholder segment in the path")]
    [InlineData(
        "/docs/{Id}",
        """{ "get": { "parameters": [{ "name": "id", "in": "path", "required": true, "schema": { "type": "integer" } }], "responses": { "204": { "description": "d" } } } }""",
        "GET /docs/{Id}: path parameter 'id' matches no placeholder segment in the path; 'Id' differs only in case")]
    public void Analyze_ReportsAPathParameterTheRouteCannotUse(string path, string item, string expected)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": { "{{path}}": {{item}} },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(LintSeverity.Warning, finding.Severity);
        Assert.Equal(expected, finding.Message);
    }

    [Fact]
    public void Analyze_IsQuietAboutAPathParameterThatNamesAPlaceholder()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/docs/{id}": {
                  "parameters": [
                    { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                  ],
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/docs/{id}/pages/{page}": {
                  "get": {
                    "parameters": [
                      { "name": "page", "in": "path", "required": true, "schema": { "type": "integer" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                },
                "/docs/{id}.json": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("3.1.0", """{ "type": ["string", "null"] }""")]
    [InlineData("3.0.3", """{ "type": "string", "nullable": true }""")]
    public void Analyze_WarnsAboutANullablePathParameter(string version, string schema)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "{{version}}",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/docs/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": {{schema}} }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(LintSeverity.Warning, finding.Severity);
        Assert.Equal(
            "GET /docs/{id}: path parameter 'id' allows null; a route segment must carry a value",
            finding.Message);
    }

    [Fact]
    public void Analyze_IsQuietAboutAPathParameterThatCannotBeNull()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/docs/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_WarnsWithoutAServerUrl()
    {
        var report = SpecLint.Analyze(Parse(
            """{ "openapi": "3.0.3", "info": { "title": "X", "version": "1" }, "paths": {}, "components": { "schemas": {} } }"""));

        Assert.Contains(report.Findings, finding => finding.Message.Contains("no absolute servers[0].url"));
    }

    [Theory]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"urn:foo"}],"paths":{},"components":{"schemas":{}}}""",
        LintSeverity.Warning,
        "servers[0].url is not an http or https URL")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://{host}/api"}],"paths":{},"components":{"schemas":{}}}""",
        LintSeverity.Error,
        "servers[0].variables.host.default is missing")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://{host}/api/{version}","variables":{"host":{"default":"api.example.com"},"version":{"enum":["v1","v2"]}}}],"paths":{},"components":{"schemas":{}}}""",
        LintSeverity.Error,
        "servers[0].variables.version.default is missing")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://api.example.com:{port}/v2","variables":{"port":{"default":8080}}}],"paths":{},"components":{"schemas":{}}}""",
        LintSeverity.Error,
        "servers[0].variables.port.default is not a string")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://{host}/api","variables":{"host":{"default":"{base}"}}}],"paths":{},"components":{"schemas":{}}}""",
        LintSeverity.Error,
        "servers[0].url still carries a template variable after substitution")]
    public void Analyze_ReportsAServerUrlItCannotUse(string json, LintSeverity severity, string expected)
    {
        var report = SpecLint.Analyze(Parse(json));

        Assert.Equal(severity == LintSeverity.Error ? 1 : 0, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Severity == severity && finding.Message.Contains(expected));
    }

    [Fact]
    public void Analyze_AcceptsAServerUrlItCanUse()
    {
        var substituted = SpecLint.Analyze(Parse(
            """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://{host}/{base}","variables":{"host":{"default":"api.example.com"},"base":{"default":"v2"}}}],"paths":{},"components":{"schemas":{}}}"""));
        var protocolRelative = SpecLint.Analyze(Parse(
            """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"$self":"https://api.example.com/v1/openapi.json","servers":[{"url":"//api.example.com/v2"}],"paths":{},"components":{"schemas":{}}}"""));

        Assert.DoesNotContain(substituted.Findings, finding => finding.Message.Contains("servers"));
        Assert.DoesNotContain(protocolRelative.Findings, finding => finding.Message.Contains("servers"));
    }

    [Theory]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://api.example.com/v2?x=1"}],"paths":{},"components":{"schemas":{}}}""",
        "carries a query; the base URL keeps the host and path only")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://api.example.com/v2#top"}],"paths":{},"components":{"schemas":{}}}""",
        "carries a fragment; the base URL keeps the host and path only")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://api.example.com/v2?x=1#top"}],"paths":{},"components":{"schemas":{}}}""",
        "carries a query and a fragment; the base URL keeps the host and path only")]
    public void Analyze_WarnsAboutAQueryOrFragmentInTheServerUrl(string json, string expected)
    {
        var report = SpecLint.Analyze(Parse(json));

        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Severity == LintSeverity.Warning && finding.Message.Contains(expected));
    }

    [Fact]
    public void Analyze_RepairsNullableInA31Document()
    {
        var document = Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": { "isbn": { "type": "string", "nullable": true } }
                  }
                }
              }
            }
            """);

        var report = SpecLint.Analyze(document, fix: true);

        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(1, report.FixedCount);
        var isbn = document["components"]!["schemas"]!["A"]!["properties"]!["isbn"]!.AsObject();
        Assert.False(isbn.ContainsKey("nullable"));
        Assert.Equal("""["string","null"]""", isbn["type"]!.ToJsonString());
        Assert.Empty(SpecLint.Analyze(document, fix: true).Findings);
    }

    [Fact]
    public void Analyze_LeavesNullableInsideAnExtensionAlone()
    {
        var document = Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "x-legacy": { "type": "string", "nullable": true },
                    "properties": { "id": { "type": "string", "nullable": true } }
                  }
                }
              }
            }
            """);

        var report = SpecLint.Analyze(document, fix: true);

        Assert.Equal(1, report.FixedCount);
        Assert.Equal(
            """{"type":"string","nullable":true}""",
            document["components"]!["schemas"]!["A"]!["x-legacy"]!.ToJsonString());
        var id = document["components"]!["schemas"]!["A"]!["properties"]!["id"]!.AsObject();
        Assert.Equal("""["string","null"]""", id["type"]!.ToJsonString());
    }

    [Fact]
    public void Analyze_RepairsNullableBelowTheNodeItConverts()
    {
        var document = Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Outer": {
                    "type": "object",
                    "nullable": true,
                    "properties": {
                      "inner": { "type": "string", "nullable": true },
                      "rows": { "type": "array", "items": { "type": "integer", "nullable": true } }
                    }
                  }
                }
              }
            }
            """);

        var report = SpecLint.Analyze(document, fix: true);

        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(3, report.FixedCount);
        Assert.Equal(
            """["object","null"]""",
            document["components"]!["schemas"]!["Outer"]!["type"]!.ToJsonString());
        var properties = document["components"]!["schemas"]!["Outer"]!["properties"]!.AsObject();
        Assert.Equal("""["string","null"]""", properties["inner"]!["type"]!.ToJsonString());
        Assert.Equal(
            """["integer","null"]""",
            properties["rows"]!["items"]!["type"]!.ToJsonString());
        Assert.Empty(SpecLint.Analyze(document, fix: true).Findings);
    }

    [Fact]
    public void Analyze_RepairsNullableOutsideComponentsSchemas()
    {
        var document = Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/docs/{id}": {
                  "get": {
                    "parameters": [
                      { "name": "id", "in": "path", "required": true, "schema": { "type": "string", "nullable": true } },
                      { "name": "q", "in": "query", "schema": { "type": "integer", "nullable": true } },
                      { "$ref": "#/components/parameters/P" }
                    ],
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/json": { "schema": { "type": "string", "nullable": true } } }
                      }
                    }
                  },
                  "post": {
                    "requestBody": {
                      "content": { "application/json": { "schema": { "type": "string", "nullable": true } } }
                    },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "parameters": {
                  "P": { "name": "p", "in": "query", "schema": { "type": "string", "nullable": true } }
                },
                "schemas": {
                  "A": { "type": "object", "properties": { "isbn": { "type": "string", "nullable": true } } }
                }
              }
            }
            """);

        var report = SpecLint.Analyze(document, fix: true);

        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(6, report.FixedCount);
        var get = document["paths"]!["/docs/{id}"]!["get"]!;
        Assert.Equal("""["string","null"]""", get["parameters"]![0]!["schema"]!["type"]!.ToJsonString());
        Assert.Equal("""["integer","null"]""", get["parameters"]![1]!["schema"]!["type"]!.ToJsonString());
        Assert.Equal(
            """["string","null"]""",
            get["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["type"]!.ToJsonString());
        var post = document["paths"]!["/docs/{id}"]!["post"]!;
        Assert.Equal(
            """["string","null"]""",
            post["requestBody"]!["content"]!["application/json"]!["schema"]!["type"]!.ToJsonString());
        Assert.Equal(
            """["string","null"]""",
            document["components"]!["parameters"]!["P"]!["schema"]!["type"]!.ToJsonString());
        Assert.Equal(
            """["string","null"]""",
            document["components"]!["schemas"]!["A"]!["properties"]!["isbn"]!["type"]!.ToJsonString());

        // The repair is idempotent, and the nullable path parameter it produced is the one
        // position whose nullability a route cannot carry, so the second pass warns about it.
        var second = SpecLint.Analyze(document, fix: true);
        Assert.Equal(0, second.ErrorCount);
        Assert.Equal(0, second.FixedCount);
        var warning = Assert.Single(second.Findings);
        Assert.Equal(LintSeverity.Warning, warning.Severity);
        Assert.Equal(
            "GET /docs/{id}: path parameter 'id' allows null; a route segment must carry a value",
            warning.Message);
    }

    [Theory]
    [InlineData("\"true\"")]
    [InlineData("1")]
    [InlineData("null")]
    [InlineData("[]")]
    public void Analyze_ReportsANullableFlagThatIsNotABoolean(string flag)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "isbn": { "type": "string", "nullable": {{flag}} } } }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/A/properties/isbn/nullable is not a boolean");
    }

    [Fact]
    public void Analyze_LeavesNullableItCannotRewriteAlone()
    {
        var document = Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/docs": {
                  "get": {
                    "parameters": [
                      { "name": "off", "in": "query", "schema": { "type": "string", "nullable": false } },
                      { "name": "remote", "in": "query", "schema": { "$ref": "#/components/schemas/Model", "nullable": true } },
                      { "name": "listed", "in": "query", "schema": { "type": ["string", "null"], "nullable": true } }
                    ],
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "nullable": { "type": "string" },
                  "Model": {
                    "type": "object",
                    "properties": {
                      "nullable": { "type": "string" },
                      "noted": {
                        "type": "string",
                        "nullable": true,
                        "example": { "type": "string", "nullable": "true" }
                      }
                    }
                  }
                }
              }
            }
            """);

        var report = SpecLint.Analyze(document, fix: true);

        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(1, report.FixedCount);
        Assert.DoesNotContain(report.Findings, finding => finding.Message.Contains("nullable", StringComparison.Ordinal) &&
            !finding.Message.Contains("nullable rewritten", StringComparison.Ordinal));
        Assert.False(document["components"]!["schemas"]!["Model"]!["properties"]!["noted"]!
            .AsObject().ContainsKey("nullable"));
        Assert.Equal(
            """{"type":"string","nullable":"true"}""",
            document["components"]!["schemas"]!["Model"]!["properties"]!["noted"]!["example"]!.ToJsonString());
    }

    [Fact]
    public void Analyze_WarnsAboutAUnionModelThatBecomesJsonElement()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Whole": { "oneOf": [{ "type": "string" }] },
                  "Val": { "type": ["string", "integer"] }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(report.Findings, finding =>
            finding.Message == "$/components/schemas/Whole: oneOf has no discriminated base, so the value is raw JSON");
        Assert.Contains(report.Findings, finding =>
            finding.Message.Contains("$/components/schemas/Val: type union [string, integer]"));
    }

    [Fact]
    public void Analyze_ReportsOneLinePerUnionShape()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "First": { "anyOf": [{ "type": "string" }, { "type": "object" }] },
                  "Second": {
                    "properties": {
                      "value": { "anyOf": [{ "type": "string" }, { "type": "object" }] }
                    }
                  },
                  "Third": { "oneOf": [{ "$ref": "#/components/schemas/First" }] }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(
            [
                "$/components/schemas/First: anyOf [string, object] has no discriminated base, so the value is raw JSON at 2 positions",
                "$/components/schemas/Third: oneOf has no discriminated base, so the value is raw JSON",
            ],
            report.Findings
                .Where(static finding => finding.Message.Contains("raw JSON", StringComparison.Ordinal))
                .Select(static finding => finding.Message));
    }

    [Fact]
    public void Analyze_ReportsOneLinePerTypeUnionShape()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "One": { "type": ["string", "integer"] },
                  "Two": { "type": ["string", "integer"] }
                }
              }
            }
            """));

        Assert.Equal(
            ["$/components/schemas/One: type union [string, integer] has no discriminated base, so the value is raw JSON at 2 positions"],
            report.Findings
                .Where(static finding => finding.Message.Contains("raw JSON", StringComparison.Ordinal))
                .Select(static finding => finding.Message));
    }

    [Fact]
    public void Analyze_IsQuietAboutTheUnionOfADiscriminatedBase()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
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
                  }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.DoesNotContain(report.Findings, finding => finding.Message.Contains("oneOf"));
    }

    [Fact]
    public void Analyze_IsQuietAboutAUnionOfADiscriminatedHierarchy()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Animal": {
                    "type": "object",
                    "discriminator": { "propertyName": "kind" },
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
                      "pet": {
                        "anyOf": [
                          { "$ref": "#/components/schemas/Cat" },
                          { "$ref": "#/components/schemas/Dog" }
                        ]
                      }
                    }
                  },
                  "Unrelated": {
                    "oneOf": [
                      { "$ref": "#/components/schemas/Cat" },
                      { "$ref": "#/components/schemas/Thing" }
                    ]
                  },
                  "Thing": { "type": "object", "properties": { "id": { "type": "string" } } }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.DoesNotContain(
            report.Findings,
            finding => finding.Message.Contains("/Pet:", StringComparison.Ordinal) ||
                finding.Message.Contains("/pet:", StringComparison.Ordinal));

        // Members in unrelated hierarchies still name no one class.
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "$/components/schemas/Unrelated: oneOf has no discriminated base, so the value is raw JSON");
    }

    [Fact]
    public void Analyze_LeavesNullableAloneInA30Document()
    {
        var document = Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "isbn": { "type": "string", "nullable": true } } }
                }
              }
            }
            """);

        var report = SpecLint.Analyze(document, fix: true);

        Assert.Equal(0, report.FixedCount);
        Assert.True(document["components"]!["schemas"]!["A"]!["properties"]!["isbn"]!.AsObject().ContainsKey("nullable"));
    }

    [Fact]
    public void Analyze_IsQuietForACompleteDocument()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "Documents", "version": "1.0" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/documents": {
                  "get": {
                    "parameters": [{ "name": "page", "in": "query", "schema": { "type": "integer" } }],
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
                    "properties": { "title": { "type": ["string", "null"] } }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ChecksTheMediaMapInsideAComponentResponse()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": { "responses": { "200": { "$ref": "#/components/responses/Ok" } } }
                }
              },
              "components": {
                "schemas": {},
                "responses": { "Ok": { "description": "ok", "content": [] } }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message.Contains("#/components/responses/Ok: content is not an object"));
    }

    [Fact]
    public void Analyze_WarnsAboutAHeaderTheMethodDoesNotCarry()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "headers": { "X-Rate": { "schema": { "type": "integer" } } },
                        "links": { "next": { "operationId": "getX" } },
                        "content": { "application/json": { "schema": { "type": "object" } } }
                      },
                      "400": {
                        "description": "bad",
                        "headers": { "X-Rate": { "schema": { "type": "integer" } } }
                      }
                    }
                  }
                },
                "/y": {
                  "get": { "responses": { "200": { "$ref": "#/components/responses/Ok" } } }
                },
                "/z": {
                  "get": {
                    "responses": {
                      "204": { "description": "done", "headers": {}, "links": {} }
                    }
                  }
                }
              },
              "components": {
                "schemas": {},
                "responses": {
                  "Ok": {
                    "description": "ok",
                    "headers": { "X-Rate": { "schema": { "type": "integer" } } },
                    "links": { "next": { "operationId": "getY" } }
                  }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(
            new[] { "GET /x response 400: response headers are not generated" },
            report.Findings
                .Where(finding => finding.Severity == LintSeverity.Warning)
                .Select(finding => finding.Message)
                .OrderBy(message => message, StringComparer.Ordinal));
    }

    [Fact]
    public void Analyze_AcceptsALinkThatNamesAnOperationAndSuppliesItsParameters()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "operationId": "getX",
                    "responses": {
                      "200": {
                        "description": "ok",
                        "links": {
                          "self": { "operationId": "getX", "parameters": { "id": "$response.body#/id" } },
                          "other": { "$ref": "#/components/links/Other" }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {},
                "links": { "Other": { "operationRef": "other.json#/paths/~1x/get" } }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ReportsALinkThatIsNotAnObjectOrNamesNoOperation()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "responses": {
                      "200": {
                        "description": "ok",
                        "links": {
                          "bad": 5,
                          "empty": { "description": "nowhere" },
                          "unreadable": { "operationId": "getX", "parameters": [] }
                        }
                      }
                    }
                  }
                }
              },
              "components": {
                "schemas": {},
                "links": { "Bad": [] }
              }
            }
            """));

        Assert.Equal(
            new[]
            {
                "GET /x response 200 link bad: link is not an object",
                "GET /x response 200 link empty: link names no operationId or operationRef",
                "GET /x response 200 link unreadable: parameters is not an object",
                "#/components/links/Bad: link is not an object",
            },
            report.Findings
                .Where(finding => finding.Severity == LintSeverity.Error)
                .Select(finding => finding.Message));
    }

    [Fact]
    public void Analyze_ReportsAResponseHeaderOrLinkMapThatIsNotAnObject()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "responses": {
                      "200": { "description": "ok", "headers": [] },
                      "201": { "description": "made", "links": 5 },
                      "202": { "description": "queued", "headers": null }
                    }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(
            new[]
            {
                "GET /x response 200: headers is not an object",
                "GET /x response 201: links is not an object",
                "GET /x response 202: headers is not an object",
            },
            report.Findings
                .Where(finding => finding.Severity == LintSeverity.Error)
                .Select(finding => finding.Message));
    }

    [Fact]
    public void Analyze_ChecksTheMediaTypesInsideAComponentRequestBody()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "post": {
                    "requestBody": { "$ref": "#/components/requestBodies/Payload" },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "components": {
                "schemas": {},
                "requestBodies": {
                  "Payload": { "content": { "application/json": null } }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message.Contains(
                "#/components/requestBodies/Payload: media type 'application/json' is not an object"));
    }

    [Fact]
    public void Analyze_IsQuietForAWellFormedComponentBody()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "post": {
                    "requestBody": { "$ref": "#/components/requestBodies/Payload" },
                    "responses": { "200": { "$ref": "#/components/responses/Ok" } }
                  }
                }
              },
              "components": {
                "schemas": { "A": { "type": "object" } },
                "responses": {
                  "Ok": {
                    "description": "ok",
                    "content": { "application/json": { "schema": { "$ref": "#/components/schemas/A" } } }
                  }
                },
                "requestBodies": {
                  "Payload": {
                    "content": { "application/json": { "schema": { "$ref": "#/components/schemas/A" } } }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ReportsARefThatNamesAnotherComponentKind()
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
                    "requestBody": { "$ref": "#/components/schemas/Doc" },
                    "responses": { "204": { "description": "done" } }
                  }
                },
                "/y": {
                  "get": {
                    "responses": { "200": { "$ref": "#/components/requestBodies/Payload" } }
                  }
                }
              },
              "components": {
                "schemas": { "Doc": { "type": "object" } },
                "requestBodies": {
                  "Payload": {
                    "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Doc" } } }
                  }
                }
              }
            }
            """));

        Assert.Equal(2, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "POST /x requestBody: $ref '#/components/schemas/Doc' names a schema, not a request body");
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "GET /y response 200: $ref '#/components/requestBodies/Payload' names a request body, "
                + "not a response");
    }

    [Theory]
    [InlineData("\"application/json\"", "content is not an object")]
    [InlineData("{ \"application/json\": null }", "media type 'application/json' is not an object")]
    public void Analyze_FollowsABodyAndAResponseRefToTheMediaMapItNames(string content, string expected)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "post": {
                    "requestBody": { "$ref": "#/x-bodies/Target" },
                    "responses": { "200": { "$ref": "#/x-responses/Target" } }
                  }
                }
              },
              "x-bodies": { "Target": { "content": {{content}} } },
              "x-responses": { "Target": { "description": "d", "content": {{content}} } }
            }
            """));

        Assert.Equal(2, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message == $"POST /x requestBody: {expected}");
        Assert.Contains(report.Findings, finding => finding.Message == $"POST /x response 200: {expected}");
    }

    [Fact]
    public void Analyze_ReportsABodyWithoutContentAndAResponseWithoutDescription()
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
                    "requestBody": { "$ref": "#/x-bodies/Empty" },
                    "responses": { "200": { "$ref": "#/x-responses/Empty" } }
                  }
                }
              },
              "x-bodies": { "Empty": { "description": "no content" } },
              "x-responses": { "Empty": {} },
              "components": {
                "requestBodies": { "Empty": { "description": "no content" } },
                "responses": { "Empty": {} }
              }
            }
            """));

        Assert.Equal(4, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message == "POST /x requestBody: content is missing");
        Assert.Contains(report.Findings, finding => finding.Message == "#/components/requestBodies/Empty: content is missing");
        Assert.Contains(report.Findings, finding => finding.Message == "POST /x response 200: description is missing");
        Assert.Contains(report.Findings, finding => finding.Message == "#/components/responses/Empty: description is missing");
    }

    [Fact]
    public void Analyze_ReportsARequestBodyWrittenAsNull()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "post": { "requestBody": null, "responses": { "204": { "description": "done" } } }
                },
                "/y": {
                  "post": { "responses": { "204": { "description": "done" } } }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal("POST /x: requestBody is not an object", finding.Message);
    }

    [Theory]
    [InlineData(8, 0)]
    [InlineData(9, 1)]
    public void Analyze_FollowsARequestBodyChainForEightHops(int references, int errors)
    {
        var document = Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "post": {
                    "requestBody": { "$ref": "#/x-bodies/Hop1" },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              }
            }
            """);
        var bodies = Chain("x-bodies", references);
        document["x-bodies"] = bodies;

        var report = SpecLint.Analyze(document);

        Assert.Equal(errors, report.ErrorCount);
        if (errors > 0)
        {
            Assert.Contains(
                report.Findings,
                finding => finding.Message ==
                    "POST /x requestBody: $ref chain does not close within eight hops");
        }
    }

    [Fact]
    public void Analyze_ReportsARequestBodyChainThatLoops()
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
                    "requestBody": { "$ref": "#/x-bodies/Hop1" },
                    "responses": { "204": { "description": "done" } }
                  }
                }
              },
              "x-bodies": {
                "Hop1": { "$ref": "#/x-bodies/Hop2" },
                "Hop2": { "$ref": "#/x-bodies/Hop1" }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal("POST /x requestBody: $ref chain loops at '#/x-bodies/Hop1'", finding.Message);
    }

    [Fact]
    public void Analyze_ChecksAMalformedComponentBodyOnce()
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
                    "requestBody": { "$ref": "#/components/requestBodies/Payload" },
                    "responses": { "200": { "$ref": "#/components/responses/Ok" } }
                  }
                }
              },
              "components": {
                "requestBodies": { "Payload": { "content": "application/json" } },
                "responses": { "Ok": { "description": "d", "content": [] } }
              }
            }
            """));

        Assert.Equal(2, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/requestBodies/Payload: content is not an object");
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/responses/Ok: content is not an object");
    }

    [Fact]
    public void Analyze_LeavesAPropertyNamedRefAlone()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": {
                      "$ref": { "type": "string" },
                      "b": { "$ref": "#/components/schemas/B" }
                    }
                  },
                  "B": { "type": "object" }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_LeavesPropertiesNamedAfterUnionKeywordsAlone()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": {
                      "oneOf": { "type": "string" },
                      "anyOf": { "type": "string" }
                    },
                    "oneOf": [{ "$ref": "#/components/schemas/B" }]
                  },
                  "B": { "type": "object", "properties": { "id": { "type": "string" } } }
                }
              }
            }
            """));

        Assert.DoesNotContain(report.Findings, finding => finding.Message.Contains("A/properties"));
        Assert.Contains(report.Findings, finding => finding.Message == "$/components/schemas/A: oneOf has no discriminated base, so the value is raw JSON");
    }

    [Fact]
    public void Analyze_LeavesPropertiesNamedAfterSchemaKeywordsAlone()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Link": {
                    "type": "object",
                    "properties": {
                      "readOnly": { "type": "boolean", "readOnly": true },
                      "enum": { "type": "string", "enum": ["a"] },
                      "type": { "type": "string" }
                    }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_IsQuietAboutWhatAnExtensionHolds()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": {
                "title": "X",
                "version": "1",
                "x-audience": { "oneOf": [{ "type": "string" }] }
              },
              "x-owner": { "anyOf": [{ "type": "string" }], "type": ["string", "integer"] },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "x-rate-limit": 100,
                "/x": {
                  "get": {
                    "x-meta": { "$ref": "#/components/schemas/Missing" },
                    "responses": {
                      "204": { "description": "d" },
                      "x-error": { "oneOf": [{ "type": "string" }] }
                    }
                  }
                }
              },
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "x-boolean": true,
                    "x-union": { "anyOf": [{ "type": "string" }] },
                    "properties": { "id": { "type": "string" } }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_StillLintsAPropertyNamedLikeAnExtension()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": { "x-legacy": { "$ref": "#/components/schemas/Missing" } }
                  }
                }
              }
            }
            """));

        var error = Assert.Single(report.Findings, finding => finding.Severity == LintSeverity.Error);
        Assert.Contains("properties/x-legacy/$ref", error.Message);
        Assert.Contains("#/components/schemas/Missing", error.Message);
    }

    [Fact]
    public void Analyze_StillLintsASchemaNamedLikeAnExtensionOrAPayloadKey()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "example": {
                    "type": "object",
                    "properties": { "a": { "$ref": "#/components/schemas/MissingOne" } }
                  },
                  "x-legacy": {
                    "type": "object",
                    "properties": { "b": { "$ref": "#/components/schemas/MissingTwo" } }
                  }
                }
              }
            }
            """));

        Assert.Equal(2, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains("/schemas/example/"));
        Assert.Contains(report.Findings, finding => finding.Message.Contains("/schemas/x-legacy/"));
    }

    [Fact]
    public void Analyze_NamesTheKeyAReferenceIsWrittenOn()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": { "/x": { "get": { "$ref": 5 } } },
              "components": { "schemas": {} }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Severity == LintSeverity.Error &&
                finding.Message == "$/paths//x/get/$ref: $ref is not a string");
    }

    [Fact]
    public void Analyze_RejectsBooleanSchemasAtEveryPositionA30DocumentReads()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": {
                      "anything": true,
                      "nothing": false,
                      "list": { "type": "array", "items": true },
                      "composed": { "allOf": [true] }
                    }
                  }
                }
              }
            }
            """));

        Assert.Equal(
            new[]
            {
                "#/components/schemas/Document/properties/anything: boolean schemas are not supported by OpenAPI 3.0",
                "#/components/schemas/Document/properties/nothing: boolean schemas are not supported by OpenAPI 3.0",
                "#/components/schemas/Document/properties/list/items: boolean schemas are not supported by OpenAPI 3.0",
                "#/components/schemas/Document/properties/composed/allOf[0]: boolean schemas are not supported by OpenAPI 3.0",
            },
            report.Findings
                .Where(finding => finding.Severity == LintSeverity.Error)
                .Select(finding => finding.Message));
    }

    [Fact]
    public void Analyze_RejectsBooleanParameterAndBodySchemasInA30Document()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "flag", "in": "query", "schema": true }
                    ],
                    "responses": { "204": { "description": "done" } }
                  },
                  "post": {
                    "requestBody": {
                      "content": { "application/json": { "schema": false } }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "headers": { "X-Rate": { "schema": true } },
                        "content": { "application/json": { "schema": true } }
                      }
                    }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(
            new[]
            {
                "#/paths//x/get/parameters[0]/schema: boolean schemas are not supported by OpenAPI 3.0",
                "#/paths//x/post/requestBody/content/application/json/schema: boolean schemas are not supported by OpenAPI 3.0",
                "#/paths//x/post/responses/200/headers/X-Rate/schema: boolean schemas are not supported by OpenAPI 3.0",
                "#/paths//x/post/responses/200/content/application/json/schema: boolean schemas are not supported by OpenAPI 3.0",
            },
            report.Findings
                .Where(finding => finding.Severity == LintSeverity.Error)
                .Select(finding => finding.Message));
    }

    [Fact]
    public void Analyze_AcceptsBooleanAdditionalPropertiesInA30Document()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://example.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "additionalProperties": false,
                    "properties": { "id": { "type": "string" } }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData(
        """{"openapi":"3.0.3","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{},"components":{"schemas":{"Foo":true}}}""",
        "boolean schemas are not supported by OpenAPI 3.0")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"responses":[]}}},"components":{"schemas":{}}}""",
        "responses is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"post":{"requestBody":{"content":{"application/json":null}},"responses":{"200":{"description":"ok"}}}}},"components":{"schemas":{}}}""",
        "media type 'application/json' is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":{},"paths":{},"components":{"schemas":{"A":{"type":"object"}}}}""",
        "servers is not an array")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":{"a":1},"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "parameters is not an array")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"post":{"requestBody":[],"responses":{"200":{"description":"ok"}}}}},"components":{"schemas":{}}}""",
        "requestBody is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{},"components":{"schemas":{},"responses":[]}}""",
        "components.responses is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{},"components":{"schemas":{},"requestBodies":"nope"}}""",
        "components.requestBodies is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":[],"components":{"schemas":{}}}""",
        "paths is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":null,"components":{"schemas":{}}}""",
        "paths is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{},"components":null}""",
        "components is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{},"components":{"schemas":null}}""",
        "components.schemas is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":[]},"components":{"schemas":{}}}""",
        "/x: path item is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":"nope"}},"components":{"schemas":{}}}""",
        "GET /x: operation is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"additionalOperations":[]}},"components":{"schemas":{}}}""",
        "/x: additionalOperations is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"responses":{"204":{"description":"d"}}},"additionalOperations":{"GET":{"responses":{"204":{"description":"d"}}}}}},"components":{"schemas":{}}}""",
        "/x: additionalOperations must not also define 'GET' through a fixed field")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"webhooks":[],"paths":{},"components":{"schemas":{}}}""",
        "webhooks is not an object")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"servers":{},"get":{"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "/x: servers is not an array")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"servers":5,"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x: servers is not an array")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"callbacks":[],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""",
        "GET /x: callbacks is not an object")]
    public void Analyze_ReportsShapesThatWouldBreakTheLoader(string json, string expected)
    {
        var report = SpecLint.Analyze(Parse(json));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message.Contains(expected));
    }

    [Fact]
    public void Analyze_IsQuietAboutEmptyCallbacksWebhooksAndServers()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "webhooks": {},
              "paths": {
                "/x": {
                  "servers": [],
                  "get": {
                    "servers": [],
                    "callbacks": {},
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_DoesNotClaimARootServerWhenTheDocumentHasNone()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "paths": {
                "/x": {
                  "servers": [{ "url": "https://path.test/v2" }],
                  "get": {
                    "servers": [{ "url": "https://operation.test/v3" }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.DoesNotContain(
            report.Findings,
            finding => finding.Message.Contains("servers are ignored", StringComparison.Ordinal));
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "no absolute servers[0].url; the client is generated without a default base URL");
        Assert.DoesNotContain(
            report.Findings,
            finding => finding.Message.Contains("root server", StringComparison.Ordinal));
    }

    [Fact]
    public void Analyze_IsQuietWhenAMultipartSchemaNamesItsParts()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "properties": {
                              "metadata": { "type": "object", "properties": {} },
                              "file": { "type": "string", "format": "binary" }
                            }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_WarnsWhenAMultipartSchemaDeclaresNoParts()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": { "type": "object", "properties": {} }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "POST /upload: multipart body declares no parts; the form is sent empty",
            finding.Message);
    }

    [Fact]
    public void Analyze_RefusesAStructuredBodyInAMediaTypeItDoesNotWrite()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/xml": {
                          "schema": {
                            "type": "object",
                            "properties": { "name": { "type": "string" } }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "POST /documents: request body media type 'application/xml' is not a syntax the generator writes, " +
            "so its structured schema is refused; declare application/json, a +json suffix, a form, multipart or text",
            finding.Message);
        Assert.Equal(LintSeverity.Error, finding.Severity);
    }

    [Fact]
    public void Analyze_FollowsAReferenceToRefuseAStructuredBodyInAnOpaqueMediaType()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/x-protobuf": {
                          "schema": { "$ref": "#/components/schemas/Document" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Document": {
                    "type": "object",
                    "properties": { "name": { "type": "string" } }
                  }
                }
              }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "POST /documents: request body media type 'application/x-protobuf' is not a syntax the generator writes, " +
            "so its structured schema is refused; declare application/json, a +json suffix, a form, multipart or text",
            finding.Message);
    }

    [Fact]
    public void Analyze_KeepsAScalarBodyWrittenInAMediaTypeItDoesNotClassify()
    {
        // A string schema is exactly the text an unclassified media type carries, so nothing is
        // refused: the client writes the caller's text with the document's own media type.
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/xml": { "schema": { "type": "string" } }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_IsQuietForASequenceBodyWrittenAsJson()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/events": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json": {
                          "itemSchema": {
                            "type": "object",
                            "properties": { "name": { "type": "string" } }
                          },
                          "itemEncoding": { "contentType": "application/vnd.event+json" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_RefusesASequenceBodyInAMediaTypeItDoesNotWrite()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/events": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/xml": {
                          "itemSchema": {
                            "type": "object",
                            "properties": { "name": { "type": "string" } }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "POST /events: request body media type 'application/xml' declares a sequence by its entries, " +
            "which the generator only writes as JSON; declare application/json, a +json suffix or a wildcard",
            finding.Message);
        Assert.Equal(LintSeverity.Error, finding.Severity);
    }

    [Fact]
    public void Analyze_ReportsAnItemSchemaThatIsNotASchema()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/events": {
                  "post": {
                    "requestBody": {
                      "content": { "application/json": { "itemSchema": "one entry" } }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "#/paths//events/post/requestBody/content/application/json: itemSchema is not a schema object",
            finding.Message);
        Assert.Equal(LintSeverity.Error, finding.Severity);
    }

    [Fact]
    public void Analyze_RefusesNoBodyWhenAWrittenRepresentationIsBesideTheOpaqueOne()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/documents": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/xml": {
                          "schema": {
                            "type": "object",
                            "properties": { "name": { "type": "string" } }
                          }
                        },
                        "application/json": {
                          "schema": {
                            "type": "object",
                            "properties": { "name": { "type": "string" } }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_IsQuietWhenAnArrayPartHoldsScalarsAndItsEncodingIsApplied()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "properties": {
                              "tags": { "type": "array", "items": { "type": "string" } },
                              "scores": { "type": "array", "items": { "type": "integer" } },
                              "file": { "type": "string", "format": "binary" }
                            }
                          },
                          "encoding": {
                            "tags": { "contentType": "text/plain" },
                            "scores": { "explode": false },
                            "file": { "contentType": "application/pdf" }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_WarnsOnlyAboutAnArrayPartThatCannotBeSentOnePartPerEntry()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "properties": {
                              "rows": { "type": "array", "items": { "$ref": "#/components/schemas/Row" } },
                              "chunks": {
                                "type": "array",
                                "items": { "type": "array", "items": { "type": "string" } }
                              },
                              "pictures": {
                                "type": "array",
                                "items": { "type": "string", "format": "binary" }
                              },
                              "names": { "type": "array", "items": { "type": [ "string", "null" ] } },
                              "extras": { "type": "array", "items": { "description": "an entry" } },
                              "sheets": {
                                "type": "array",
                                "items": { "type": "string", "format": "binary" }
                              }
                            }
                          },
                          "encoding": {
                            "sheets": { "explode": false }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Row": { "type": "object", "properties": { "n": { "type": "integer" } } }
                }
              }
            }
            """));

        Assert.Equal(2, report.Findings.Count);
        foreach (var part in new[] { "pictures", "extras" })
        {
            Assert.Contains(
                report.Findings,
                finding => finding.Message ==
                    $"POST /upload: multipart part '{part}' is an array of items that cannot be sent one part per entry - a file or an entry typed as raw JSON; one JSON part is sent instead");
        }
    }

    [Fact]
    public void Analyze_WarnsAboutWhatTheEncodingOfAPartLeavesUnapplied()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "properties": {
                              "file": { "type": "string", "format": "binary" },
                              "tags": { "type": "array", "items": { "type": "string" } }
                            }
                          },
                          "encoding": {
                            "file": {
                              "style": "spaceDelimited",
                              "headers": { "X-Part": { "schema": { "type": "string" } } },
                              "allowReserved": true
                            },
                            "tags": { "contentType": "image/*" }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(4, report.Findings.Count);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "POST /upload: multipart part 'file' encoding style 'spaceDelimited' is not read");
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "POST /upload: multipart part 'file' encoding header 'X-Part' writes no value; it is not sent");
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "POST /upload: multipart part 'file' encoding allowReserved is not read");
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "POST /upload: multipart part 'tags' encoding contentType 'image/*' is not a media type and is not applied");
    }

    [Fact]
    public void Analyze_AcceptsTheHeadersAPartWritesAValueFor()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "properties": {
                              "file": { "type": "string", "format": "binary" }
                            }
                          },
                          "encoding": {
                            "file": {
                              "headers": {
                                "X-Example": { "example": "one" },
                                "X-Default": { "schema": { "type": "string", "default": "raw" } },
                                "X-Const": { "schema": { "type": "string", "const": "fixed" } },
                                "X-Enum": { "schema": { "type": "string", "enum": ["sole"] } }
                              }
                            }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_WarnsWhenAMultipartSchemaNamesNoProperties()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": { "type": "object" }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "POST /upload: multipart body schema names no parts; one file part named 'files[0]' is sent",
            finding.Message);
    }

    [Fact]
    public void Analyze_IsQuietForASingleBinaryMultipartPart()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "properties": { "attachment": { "type": "string", "format": "binary" } }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_LeavesTheMultipartRepresentationAloneWhenJsonIsSelected()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json": { "schema": { "type": "object", "properties": {} } },
                        "multipart/form-data": {
                          "schema": {
                            "type": "object",
                            "properties": {
                              "one": { "type": "string", "format": "binary" },
                              "two": { "type": "string", "format": "binary" }
                            }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ReportsTheEncodingAMultipartBodyIsSentAs()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "multipart/mixed": {
                          "schema": {
                            "type": "object",
                            "properties": { "file": { "type": "string", "format": "binary" } }
                          }
                        }
                      }
                    },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "POST /upload: 'multipart/mixed' is sent as multipart/form-data",
            finding.Message);
    }

    [Fact]
    public void Analyze_ReadsThePartsOfAReferencedMultipartBody()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/upload": {
                  "post": {
                    "requestBody": { "$ref": "#/components/requestBodies/Upload" },
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "UploadForm": {
                    "type": "object",
                    "properties": {
                      "front": { "type": "string", "format": "binary" },
                      "back": { "type": "string", "format": "binary" }
                    }
                  }
                },
                "requestBodies": {
                  "Upload": {
                    "content": {
                      "multipart/form-data": {
                        "schema": { "$ref": "#/components/schemas/UploadForm" }
                      }
                    }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ReportsAllowReservedOutsideAQueryParameter()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/search": {
                  "get": {
                    "parameters": [
                      {
                        "name": "q",
                        "in": "query",
                        "allowReserved": true,
                        "schema": { "type": "string" }
                      },
                      {
                        "name": "X-Tag",
                        "in": "header",
                        "allowReserved": true,
                        "schema": { "type": "string" }
                      }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        var finding = Assert.Single(report.Findings);
        Assert.Equal(
            "GET /search: allowReserved on header parameter 'X-Tag' is ignored; only a query parameter keeps reserved characters",
            finding.Message);
    }

    [Fact]
    public void Analyze_IsQuietAboutAnAllowReservedQueryParameter()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/search": {
                  "get": {
                    "parameters": [
                      {
                        "name": "q",
                        "in": "query",
                        "allowReserved": true,
                        "schema": { "type": "string" }
                      }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("CO PY")]
    [InlineData("CO/PY")]
    [InlineData("")]
    [InlineData("BRÜCKE")]
    public void Analyze_ReportsAnAdditionalOperationKeyThatIsNotAMethodToken(string method)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "additionalOperations": {
                    "{{method}}": { "responses": { "204": { "description": "d" } } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                $"/x: additionalOperations key '{method}' is not an HTTP method token");
    }

    [Fact]
    public void Analyze_WarnsAboutAMethodWrittenBesideTheFixedVerbs()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": { "responses": { "204": { "description": "d" } } },
                  "connect": { "responses": { "204": { "description": "d" } } }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        var warning = Assert.Single(report.Findings);
        Assert.Equal(
            "/x: 'connect' is not a path item field; a method without a fixed field belongs inside additionalOperations",
            warning.Message);
    }

    [Fact]
    public void Analyze_IsQuietAboutTheFieldsAPathItemHolds()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.2.1",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "summary": "One path",
                  "description": "One path",
                  "servers": [],
                  "parameters": [],
                  "x-trace": { "note": "kept" },
                  "get": { "responses": { "204": { "description": "d" } } },
                  "additionalOperations": {
                    "M-SEARCH": { "responses": { "204": { "description": "d" } } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("""{ "/a": { "$ref": "#/paths/~1a" } }""", "#/paths/~1a")]
    [InlineData("""{ "/a": { "$ref": "#/paths/~1b" }, "/b": { "$ref": "#/paths/~1a" } }""", "#/paths/~1b")]
    public void Analyze_ReportsAPathItemRefChainThatLoops(string paths, string looped)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {{paths}},
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == $"/a: path item $ref chain loops at '{looped}'");
    }

    [Fact]
    public void Analyze_ReportsAPathItemRefWhoseTargetIsNotAnObject()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/a": { "$ref": "#/info/title" }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "/a: path item $ref '#/info/title' does not name an object");
    }

    [Fact]
    public void Analyze_IsQuietAboutAPathItemRefChain()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/a": { "$ref": "#/components/pathItems/One" }
              },
              "components": {
                "schemas": {},
                "pathItems": {
                  "One": { "$ref": "#/components/pathItems/Two" },
                  "Two": { "get": { "responses": { "204": { "description": "d" } } } }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ReadsADeepObjectParameterBehindAPathItemRef()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/y": { "$ref": "#/components/pathItems/P" }
              },
              "components": {
                "schemas": {},
                "pathItems": {
                  "P": {
                    "get": {
                      "parameters": [
                        { "name": "f", "in": "query", "style": "deepObject", "schema": { "type": "object" } },
                        { "name": "X-F", "in": "header", "style": "deepObject", "schema": { "type": "object" } }
                      ],
                      "responses": { "204": { "description": "done" } }
                    }
                  }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "GET /y: deepObject parameter 'X-F' is not serialized on a header parameter");
    }

    [Fact]
    public void Analyze_ChecksAPathItemRefTheWayTheLoaderMergesIt()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/y": { "$ref": "#/components/pathItems/P", "parameters": [] }
              },
              "components": {
                "schemas": {},
                "pathItems": {
                  "P": {
                    "parameters": [
                      { "name": "f", "in": "query", "style": "deepObject", "schema": { "type": "object" } }
                    ],
                    "get": { "responses": { "204": { "description": "done" } } }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[\"string\", 5]")]
    [InlineData("{}")]
    public void Analyze_ReportsATypeThatIsNotAStringOrAnArrayOfStrings(string type)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": { "value": { "type": {{type}} } }
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "#/components/schemas/A/properties/value/type is not a string or an array of strings");
    }

    [Fact]
    public void Analyze_AcceptsATypeNameOrAnArrayOfThem()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": {
                      "one": { "type": "string" },
                      "two": { "type": ["string", "null"] },
                      "three": { "type": [] }
                    }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_AcceptsATypeArrayInA30Document()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "a": { "type": ["string", "null"] } } }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("\"string\"")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("null")]
    public void Analyze_ReportsAnItemsThatIsNotASchema(string items)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "array",
                    "items": {{items}}
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/A/items is not a schema object");
    }

    [Fact]
    public void Analyze_AcceptsComponentMapMembersNamedSchema()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/items": {
                  "get": {
                    "parameters": [{ "$ref": "#/components/parameters/schema" }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": { "Item": { "type": "object" } },
                "parameters": {
                  "schema": {
                    "in": "query",
                    "name": "schema",
                    "required": false,
                    "schema": { "type": "string" }
                  }
                },
                "requestBodies": {
                  "schema": {
                    "required": true,
                    "content": { "application/json": { "schema": { "type": "object" } } }
                  }
                },
                "headers": {
                  "schema": { "schema": { "type": "string" } }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_StillChecksTheSchemaOfAParameterNamedSchema()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": { "Item": { "type": "object" } },
                "parameters": {
                  "schema": {
                    "in": "query",
                    "name": "schema",
                    "schema": { "type": "array", "items": 5 }
                  }
                }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/parameters/schema/schema/items is not a schema object");
    }

    [Theory]
    [InlineData("\"petType\"")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("null")]
    public void Analyze_ReportsADiscriminatorThatIsNotAnObject(string discriminator)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": { "petType": { "type": "string" } },
                    "discriminator": {{discriminator}}
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/Pet/discriminator is not an object");
    }

    [Theory]
    [InlineData("properties", "[]")]
    [InlineData("properties", "\"petType\"")]
    [InlineData("required", "\"petType\"")]
    [InlineData("required", "[5]")]
    [InlineData("required", "null")]
    public void Analyze_ReportsAContainerTheLoaderCannotRead(string keyword, string value)
    {
        var expected = keyword == "properties"
            ? $"{keyword} is not an object"
            : $"{keyword} is not an array of strings";
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "{{keyword}}": {{value}}
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == $"#/components/schemas/Pet/{expected}");
    }

    [Theory]
    [InlineData("\"true\"")]
    [InlineData("1")]
    [InlineData("[]")]
    [InlineData("null")]
    public void Analyze_ReportsAReadOnlyThatIsNotABoolean(string readOnly)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": { "id": { "type": "string", "readOnly": {{readOnly}} } }
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/Pet/properties/id/readOnly is not a boolean");
    }

    [Theory]
    [InlineData("\"true\"")]
    [InlineData("1")]
    [InlineData("[]")]
    [InlineData("null")]
    public void Analyze_ReportsAWriteOnlyThatIsNotABoolean(string writeOnly)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": { "secret": { "type": "string", "writeOnly": {{writeOnly}} } }
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/Pet/properties/secret/writeOnly is not a boolean");
    }

    [Theory]
    [InlineData("\"open,closed\"")]
    [InlineData("5")]
    [InlineData("{}")]
    [InlineData("null")]
    public void Analyze_ReportsAnEnumThatIsNotAnArray(string values)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": { "state": { "type": "string", "enum": {{values}} } }
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/Pet/properties/state/enum is not an array");
    }

    [Theory]
    [InlineData("[\"string\", \"string\"]")]
    [InlineData("[\"null\", \"string\", \"string\"]")]
    public void Analyze_IsQuietAboutARepeatedTypeName(string type)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": { "state": { "type": {{type}} } }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_NamesEachTypeInAUnionOnce()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": { "state": { "type": ["string", "string", "integer"] } }
                  }
                }
              }
            }
            """));

        Assert.Equal(1, report.Findings.Count(static finding => finding.Severity == LintSeverity.Warning));
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "$/components/schemas/Pet/properties/state: type union [string, integer] has no discriminated base, so the value is raw JSON");
    }

    [Fact]
    public void Analyze_ChecksASchemaOutsideComponentsForTheSameShapes()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "q", "in": "query", "schema": { "type": "string", "discriminator": "kind" } },
                      { "name": "r", "in": "query", "schema": { "type": "string", "readOnly": "true" } },
                      { "name": "s", "in": "query", "schema": { "enum": "open" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(3, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/paths//x/get/parameters[0]/schema/discriminator is not an object");
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/paths//x/get/parameters[1]/schema/readOnly is not a boolean");
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/paths//x/get/parameters[2]/schema/enum is not an array");
    }

    [Fact]
    public void Analyze_AcceptsAWellFormedDiscriminatorAndContainers()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": {
                    "type": "object",
                    "properties": { "petType": { "type": "string" } },
                    "required": ["petType"],
                    "discriminator": { "propertyName": "petType" }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_AcceptsABooleanItemsInA31Document()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": { "schemas": { "A": { "type": "array", "items": true } } }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("\"string\"")]
    [InlineData("null")]
    [InlineData("[]")]
    public void Analyze_ReportsASchemaKeywordThatIsNotASchema(string schema)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [{ "name": "q", "in": "query", "schema": {{schema}} }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/paths//x/get/parameters[0]/schema is not a schema object");
    }

    [Fact]
    public void Analyze_ChecksAMediaTypeSchemaAndAComponentParameterSchema()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "post": {
                    "parameters": [{ "$ref": "#/components/parameters/P" }],
                    "requestBody": {
                      "content": { "application/json": { "schema": 5 } }
                    },
                    "responses": {
                      "200": {
                        "description": "ok",
                        "content": { "application/json": { "schema": "text" } }
                      }
                    }
                  }
                }
              },
              "components": {
                "parameters": { "P": { "name": "p", "in": "query", "schema": [] } },
                "schemas": {}
              }
            }
            """));

        Assert.Equal(3, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "#/paths//x/post/requestBody/content/application/json/schema is not a schema object");
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "#/paths//x/post/responses/200/content/application/json/schema is not a schema object");
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/parameters/P/schema is not a schema object");
    }

    [Fact]
    public void Analyze_ChecksASchemaBelowTheNodeItEnters()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "properties": {
                      "rows": {
                        "type": "array",
                        "items": {
                          "type": "object",
                          "properties": { "cell": { "type": 5 } }
                        }
                      }
                    },
                    "allOf": [{ "properties": { "part": { "items": "string" } } }]
                  }
                }
              }
            }
            """));

        Assert.Equal(2, report.ErrorCount);
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "#/components/schemas/A/properties/rows/items/properties/cell/type is not a string or an array of strings");
        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "#/components/schemas/A/allOf[0]/properties/part/items is not a schema object");
    }

    [Fact]
    public void Analyze_LeavesAPayloadAndANameMapAlone()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": {
                    "type": "object",
                    "example": { "type": 5, "items": "string" },
                    "default": { "type": 5 },
                    "x-internal": { "type": 5 },
                    "properties": { "value": { "type": "string" } }
                  },
                  "B": {
                    "type": "object",
                    "properties": {
                      "type": { "type": "string" },
                      "items": { "type": "integer" },
                      "schema": { "type": "boolean" }
                    }
                  }
                }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_StillAcceptsABooleanSchemaInA31Document()
    {
        var report = SpecLint.Analyze(
            Parse(
                """
                {
                  "openapi": "3.1.0",
                  "info": { "title": "X", "version": "1" },
                  "servers": [{ "url": "https://x.test/v1" }],
                  "paths": {
                    "/x": {
                      "get": {
                        "parameters": [{ "name": "q", "in": "query", "schema": true }],
                        "responses": { "204": { "description": "d" } }
                      }
                    }
                  },
                  "components": { "schemas": { "Foo": true } }
                }
                """),
            fix: true);

        Assert.Empty(report.Findings);
    }

    [Theory]
    [InlineData("3.1.0")]
    [InlineData("3.2.1")]
    public void Analyze_WarnsAboutAFalseSchemaInA31And32(string version)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "{{version}}",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [{ "name": "q", "in": "query", "schema": false }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": {
                  "Nothing": false,
                  "Doc": {
                    "type": "object",
                    "properties": {
                      "nothing": false,
                      "list": { "type": "array", "items": false },
                      "composed": { "allOf": [false] },
                      "closed": { "type": "object", "additionalProperties": false }
                    }
                  }
                }
              }
            }
            """));

        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(
            new[]
            {
                "#/components/schemas/Doc/properties/composed/allOf[0]: a false schema accepts no value, which no generated type can express",
                "#/components/schemas/Doc/properties/list/items: a false schema accepts no value, which no generated type can express",
                "#/components/schemas/Doc/properties/nothing: a false schema accepts no value, which no generated type can express",
                "#/components/schemas/Nothing: a false schema accepts no value, which no generated type can express",
                "#/paths//x/get/parameters[0]/schema: a false schema accepts no value, which no generated type can express",
            },
            report.Findings
                .Where(finding => finding.Severity == LintSeverity.Warning)
                .Select(finding => finding.Message)
                .OrderBy(message => message, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[{"name":"q","in":"query","content":{}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[{"name":"q","in":"query","content":{"application/json":{}}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""")]
    [InlineData(
        """{"openapi":"3.1.0","info":{"title":"X","version":"1"},"servers":[{"url":"https://x.test/v1"}],"paths":{"/x":{"get":{"parameters":[{"name":"q","in":"query","content":{"application/json":{"description":"no schema"}}}],"responses":{"204":{"description":"d"}}}}},"components":{"schemas":{}}}""")]
    public void Analyze_WarnsAboutAParameterContentThatHoldsNoSchema(string json)
    {
        var report = SpecLint.Analyze(Parse(json));

        Assert.Equal(0, report.ErrorCount);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(LintSeverity.Warning, finding.Severity);
        Assert.Equal("GET /x: parameter 'q' has 'content' but no schema to read", finding.Message);
    }

    [Theory]
    [InlineData("[]", "GET /x: parameter 'q' content is not an object")]
    [InlineData(
        """{"application/json":null}""",
        "GET /x: parameter 'q' media type 'application/json' is not an object")]
    public void Analyze_ReportsParameterContentTheLoaderCannotRead(string content, string expected)
    {
        var report = SpecLint.Analyze(Parse(
            $$"""
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [{ "name": "q", "in": "query", "content": {{content}} }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": {} }
            }
            """));

        Assert.Equal(1, report.ErrorCount);
        Assert.Contains(report.Findings, finding => finding.Message == expected);
    }

    [Fact]
    public void Analyze_IsQuietAboutParameterContentThatHoldsASchema()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "q", "in": "query", "content": { "application/json": { "schema": { "type": "string" } } } },
                      { "name": "r", "in": "query", "content": { "text/plain": { "$ref": "#/components/x-media" } } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": {},
                "x-media": { "schema": { "type": "integer" } }
              }
            }
            """));

        Assert.Empty(report.Findings);
    }

    [Fact]
    public void Analyze_ReportsANonObjectSchemaBelowAPropertyAndAnAllOfPart()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "type": "object", "properties": { "x": 5 }, "allOf": [5] }
                }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/A/properties/x is not a schema object");
        Assert.Contains(
            report.Findings,
            finding => finding.Message == "#/components/schemas/A/allOf[0] is not a schema object");
    }

    [Fact]
    public void Analyze_ReportsAPathsMemberThatIsNotAPathTemplate()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "plain": { "get": { "responses": { "204": { "description": "d" } } } },
                "x-internal": { "get": { "responses": { "204": { "description": "d" } } } }
              },
              "components": { "schemas": { "A": { "type": "object" } } }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "plain: a path template must begin with '/'");
        Assert.DoesNotContain(
            report.Findings,
            finding => finding.Message.Contains("x-internal"));
    }

    [Fact]
    public void Analyze_ReportsARefToANonObjectParameter()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [{ "$ref": "#/components/parameters/P" }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": { "A": { "type": "object" } },
                "parameters": { "P": 5 }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "GET /x: $ref '#/components/parameters/P' does not name an object");
    }

    [Fact]
    public void Analyze_ReportsAParameterRefChainThatLoops()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [{ "$ref": "#/components/parameters/P1" }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": { "A": { "type": "object" } },
                "parameters": {
                  "P1": { "$ref": "#/components/parameters/P2" },
                  "P2": { "$ref": "#/components/parameters/P1" }
                }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "GET /x: $ref chain loops at '#/components/parameters/P1'");
    }

    [Fact]
    public void Analyze_ReportsAParameterRefChainLongerThanEightHops()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [{ "$ref": "#/components/parameters/P1" }],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": { "A": { "type": "object" } },
                "parameters": {
                  "P1": { "$ref": "#/components/parameters/P2" },
                  "P2": { "$ref": "#/components/parameters/P3" },
                  "P3": { "$ref": "#/components/parameters/P4" },
                  "P4": { "$ref": "#/components/parameters/P5" },
                  "P5": { "$ref": "#/components/parameters/P6" },
                  "P6": { "$ref": "#/components/parameters/P7" },
                  "P7": { "$ref": "#/components/parameters/P8" },
                  "P8": { "$ref": "#/components/parameters/P9" },
                  "P9": { "$ref": "#/components/parameters/P10" },
                  "P10": { "name": "q", "in": "query", "schema": { "type": "string" } }
                }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "GET /x: $ref chain does not close within eight hops");
    }

    [Fact]
    public void Analyze_WarnsAboutANullablePathParameterThroughASchemaRef()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/docs/{id}": {
                  "get": {
                    "parameters": [
                      {
                        "name": "id",
                        "in": "path",
                        "required": true,
                        "schema": { "$ref": "#/components/schemas/Id" }
                      }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": {
                "schemas": { "Id": { "type": ["string", "null"] } }
              }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "GET /docs/{id}: path parameter 'id' allows null; a route segment must carry a value");
    }

    [Fact]
    public void Analyze_CountsAnOverriddenQuerystringOnce()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "parameters": [
                    {
                      "name": "filter",
                      "in": "querystring",
                      "content": { "application/json": { "schema": { "type": "object" } } }
                    }
                  ],
                  "get": {
                    "parameters": [
                      {
                        "name": "filter",
                        "in": "querystring",
                        "content": { "application/json": { "schema": { "type": "object" } } }
                      }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": { "A": { "type": "object" } } }
            }
            """));

        Assert.DoesNotContain(
            report.Findings,
            finding => finding.Message.Contains("at most one querystring parameter"));
        Assert.DoesNotContain(
            report.Findings,
            finding => finding.Message.Contains("query and querystring parameters cannot be combined"));
    }

    [Fact]
    public void Analyze_ReadsACallbackAndItsWebhook()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "responses": { "204": { "description": "d" } },
                    "callbacks": {
                      "onEvent": {
                        "{$request.body#/url}": {
                          "post": {
                            "requestBody": {
                              "content": {
                                "application/json": {
                                  "schema": {
                                    "nullable": "yes",
                                    "oneOf": [{ "type": "string" }, { "type": "integer" }]
                                  }
                                }
                              }
                            },
                            "responses": { "200": { "description": "ok" } }
                          }
                        }
                      }
                    }
                  }
                }
              },
              "webhooks": {
                "newIssue": {
                  "post": {
                    "requestBody": {
                      "content": {
                        "application/json": {
                          "schema": { "$ref": "#/components/schemas/Missing" }
                        }
                      }
                    },
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              },
              "components": { "schemas": { "A": { "type": "object" } } }
            }
            """));

        Assert.Equal(2, report.ErrorCount);
        Assert.DoesNotContain(report.Findings, finding => finding.Message.Contains("callbacks are not generated"));
        Assert.Contains(report.Findings, finding => finding.Message.EndsWith("/nullable is not a boolean", StringComparison.Ordinal));
        Assert.Contains(
            report.Findings,
            finding => finding.Message.Contains("oneOf") && finding.Message.Contains("has no discriminated base, so the value is raw JSON"));

        // A webhook's operations are read like a path's, so a payload written as a reference is
        // resolved: this one names no schema, and that is reported where the document writes it.
        Assert.Contains(
            report.Findings,
            finding => finding.Message.Contains("/webhooks/newIssue/post/requestBody") &&
                finding.Message.Contains("does not resolve"));
    }

    [Fact]
    public void Analyze_ReportsAnAllowReservedThatIsNotABoolean()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "q", "in": "query", "allowReserved": "yes", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": { "A": { "type": "object" } } }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "GET /x: parameter 'q' allowReserved is not a boolean");
    }

    [Fact]
    public void Analyze_ReportsAnAllowEmptyValueThatIsNotABoolean()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.0.3",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "q", "in": "query", "allowEmptyValue": "yes", "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": { "A": { "type": "object" } } }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message == "GET /x: parameter 'q' allowEmptyValue is not a boolean");
    }

    [Fact]
    public void Analyze_ReportsAnAllowEmptyValueOnAParameterThatCannotSendOne()
    {
        var report = SpecLint.Analyze(Parse(
            """
            {
              "openapi": "3.1.0",
              "info": { "title": "X", "version": "1" },
              "servers": [{ "url": "https://x.test/v1" }],
              "paths": {
                "/x": {
                  "get": {
                    "parameters": [
                      { "name": "X-Empty", "in": "header", "allowEmptyValue": true, "schema": { "type": "string" } }
                    ],
                    "responses": { "204": { "description": "d" } }
                  }
                }
              },
              "components": { "schemas": { "A": { "type": "object" } } }
            }
            """));

        Assert.Contains(
            report.Findings,
            finding => finding.Message ==
                "GET /x: allowEmptyValue on header parameter 'X-Empty' is ignored; only a query parameter sends an empty value");
    }

    /// <summary>
    /// A body reached through <paramref name="references"/> <c>$ref</c>s counted from the use site:
    /// the operation's own reference, one per intermediate hop, and the object at the end.
    /// </summary>
    private static JsonObject Chain(string folder, int references)
    {
        var map = new JsonObject
        {
            ["Body"] = new JsonObject
            {
                ["description"] = "d",
                ["content"] = new JsonObject
                {
                    ["text/plain"] = new JsonObject
                    {
                        ["schema"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
        };

        for (var hop = references - 1; hop >= 1; hop--)
        {
            var next = hop == references - 1 ? "Body" : $"Hop{hop + 1}";
            map[$"Hop{hop}"] = new JsonObject { ["$ref"] = $"#/{folder}/{next}" };
        }

        return map;
    }

    private static JsonObject Parse(string json) => JsonNode.Parse(json)!.AsObject();
}