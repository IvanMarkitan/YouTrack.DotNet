using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards the finding hierarchy: one <c>Match</c> decides a rule's severity and text, and a rule is
/// the case a caller selects rather than the sentence it happens to print.
/// </summary>
public sealed class LintFindingTests
{
    [Fact]
    public void Match_DecidesEachRulesSeverityAndText()
    {
        (LintFinding Finding, LintSeverity Severity, string Message)[] cases =
        [
            (new LintFinding.VersionMissing(),
                LintSeverity.Error,
                "missing 'openapi' version; expected OpenAPI 3.0.x, 3.1.x or 3.2.x"),
            (new LintFinding.SwaggerVersion("2.0"),
                LintSeverity.Error,
                "Swagger 2.0 documents are not supported; expected OpenAPI 3.0.x, 3.1.x or 3.2.x"),
            (new LintFinding.VersionUnsupported("4.0.0"),
                LintSeverity.Error,
                "unsupported OpenAPI version '4.0.0'; expected OpenAPI 3.0.x, 3.1.x or 3.2.x"),
            (new LintFinding.InfoBlockMissing(),
                LintSeverity.Warning,
                "no info block; refresh cannot name the spec file"),
            (new LintFinding.SchemaNamesCollide("FooBar", ["FooBar", "foo-bar"]),
                LintSeverity.Error,
                "schemas FooBar, foo-bar all map to the C# type 'FooBar'"),
            (new LintFinding.SchemaMemberNotAnObject("#/components/schemas/A", "properties", "x"),
                LintSeverity.Error,
                "#/components/schemas/A/properties/x is not a schema object"),
            (new LintFinding.SchemaListItemNotAnObject("#/components/schemas/A/allOf", 2),
                LintSeverity.Error,
                "#/components/schemas/A/allOf[2] is not a schema object"),
            (new LintFinding.PathItemFieldUnknown("/x", "getx"),
                LintSeverity.Warning,
                "/x: 'getx' is not a path item field; a method without a fixed field belongs inside additionalOperations"),
            (new LintFinding.StructuredBodyNotWritten("POST /documents", "application/xml"),
                LintSeverity.Error,
                "POST /documents: request body media type 'application/xml' is not a syntax the generator writes, so its structured schema is refused; declare application/json, a +json suffix, a form, multipart or text"),
            (new LintFinding.MultipartEntryCannotBeSplit("POST /upload", "files"),
                LintSeverity.Warning,
                "POST /upload: multipart part 'files' is an array of items that cannot be sent one part per entry - a file or an entry typed as raw JSON; one JSON part is sent instead"),
            (new LintFinding.MultipartContentTypeNotAMediaType("POST /upload", "files", "text/*"),
                LintSeverity.Warning,
                "POST /upload: multipart part 'files' encoding contentType 'text/*' is not a media type and is not applied"),
            (new LintFinding.PathParameterMatchesNoPlaceholder("GET /x", "Id", null),
                LintSeverity.Warning,
                "GET /x: path parameter 'Id' matches no placeholder segment in the path"),
            (new LintFinding.PathParameterMatchesNoPlaceholder("GET /x", "Id", "id"),
                LintSeverity.Warning,
                "GET /x: path parameter 'Id' matches no placeholder segment in the path; 'id' differs only in case"),
            (new LintFinding.UnionHasNoModel("$/components/schemas/A", "oneOf", "ref", false, 1),
                LintSeverity.Warning,
                "$/components/schemas/A: oneOf has no discriminated base, so the value is raw JSON"),
            (new LintFinding.UnionHasNoModel("$/components/schemas/A", "type union", "string, integer", true, 3),
                LintSeverity.Warning,
                "$/components/schemas/A: type union [string, integer] has no discriminated base, so the value is raw JSON at 3 positions"),
            (new LintFinding.ServerBaseUrlMissing(null),
                LintSeverity.Warning,
                "no absolute servers[0].url; the client is generated without a default base URL"),
            (new LintFinding.ServerBaseUrlMissing("https://fallback.test/v1"),
                LintSeverity.Warning,
                "no absolute servers[0].url; the base URL falls back to https://fallback.test/v1"),
            (new LintFinding.ServerUrlNotHttp(null),
                LintSeverity.Warning,
                "servers[0].url is not an http or https URL; the client is generated without a default base URL"),
            (new LintFinding.ServerUrlRelative("https://fallback.test/v1"),
                LintSeverity.Warning,
                "servers[0].url is relative; it is resolved against an absolute $self, otherwise the base URL falls back to https://fallback.test/v1"),
            (new LintFinding.RefNamesOtherKind("#/paths/x/$ref", "#/components/schemas/B", "schemas", "responses"),
                LintSeverity.Error,
                "#/paths/x/$ref: $ref '#/components/schemas/B' names a schema, not a response"),
            (new LintFinding.NullableRewritten("#/components/schemas/A", "string"),
                LintSeverity.Fixed,
                "#/components/schemas/A: nullable rewritten as type [string, null]"),
        ];

        foreach (var (finding, severity, message) in cases)
        {
            Assert.Equal((severity, message), finding.Match());
            Assert.Equal(severity, finding.Severity);
            Assert.Equal(message, finding.Message);
        }
    }

    [Fact]
    public void Analyze_ReportsARuleACallerCanSelectByCaseAndData()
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
                      { "name": "page", "in": "query", "schema": { "type": "string" } },
                      { "name": "page", "in": "query", "schema": { "type": "string" } }
                    ],
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """));

        var duplicate = Assert.IsType<LintFinding.DuplicateParameter>(
            Assert.Single(report.Findings, finding => finding is LintFinding.DuplicateParameter));

        Assert.Equal("GET /x", duplicate.Where);
        Assert.Equal("query", duplicate.Location);
        Assert.Equal("page", duplicate.Name);
        Assert.Equal(LintSeverity.Error, duplicate.Severity);
    }

    [Fact]
    public void EveryRule_IsASealedCaseOfTheHierarchy()
    {
        var cases = typeof(LintFinding).GetNestedTypes();

        Assert.NotEmpty(cases);
        Assert.All(cases, type =>
        {
            Assert.True(type.IsSealed, $"{type.Name} is not sealed");
            Assert.Equal(typeof(LintFinding), type.BaseType);
        });
    }

    private static JsonObject Parse(string json) => JsonNode.Parse(json)!.AsObject();
}