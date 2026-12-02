using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace YouTrack.DotNet.Generator;

/// <summary>One place where a document stops matching the official OpenAPI JSON Schema.</summary>
internal sealed record SchemaFinding(string Location, string Message);

/// <summary>
/// Validates a document against the JSON Schema published with its OpenAPI version, so the
/// generator's input contract is the specification's contract and not a local approximation.
/// The schemas are embedded from spec.openapis.org; see <c>tools/vendor_openapi_schemas.py</c>.
/// </summary>
internal static class SpecSchemaValidator
{
    private static readonly Dictionary<string, JsonSchema> Schemas = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    /// <summary>The schema version a document is checked against, such as <c>3.2</c>.</summary>
    public static string? VersionOf(JsonObject document) => SpecDocument.Dialect(document);

    public static IReadOnlyList<SchemaFinding> Validate(JsonObject document)
    {
        var dialect = VersionOf(document);
        if (dialect is null)
        {
            return [new SchemaFinding(
                "#/openapi",
                "missing or unsupported version; expected OpenAPI 3.0.x, 3.1.x or 3.2.x")];
        }

        var schema = SchemaFor(dialect);
        using var json = JsonDocument.Parse(document.ToJsonString());
        var result = schema.Evaluate(json.RootElement, new EvaluationOptions
        {
            OutputFormat = OutputFormat.List,
            RequireFormatValidation = false,
        });

        if (result.IsValid)
        {
            return [];
        }

        // The schema composes parameter and media type rules with anyOf, so a single mistake
        // produces failures for every branch. Keep one message per location instead of the
        // branch noise, and stop after enough findings to fix the document in passes.
        var findings = new List<SchemaFinding>();
        var seen = new HashSet<(string Location, string Message)>();
        foreach (var detail in result.Details ?? [])
        {
            if (detail.IsValid || detail.Errors is null)
            {
                continue;
            }

            var pointer = detail.InstanceLocation.ToString();
            var location = pointer.Length == 0 ? "#" : "#" + pointer;
            foreach (var (keyword, message) in detail.Errors)
            {
                var text = $"{keyword}: {message}";
                if (seen.Add((location, text)))
                {
                    findings.Add(new SchemaFinding(location, text));
                }
            }
        }

        if (findings.Count == 0)
        {
            return [new SchemaFinding("#", "the document does not match the official schema")];
        }

        // A failed anyOf reports its branches at the root as well as the real mistake deeper in
        // the document. Once a specific location exists, the root alternatives only add noise.
        var specific = findings.Where(finding => finding.Location != "#").ToList();
        return specific.Count > 0 ? specific : findings;
    }

    private static JsonSchema SchemaFor(string dialect)
    {
        lock (Gate)
        {
            if (Schemas.TryGetValue(dialect, out var cached))
            {
                return cached;
            }

            var name = $"Schemas.openapi-{dialect}.json";
            using var stream = typeof(SpecSchemaValidator).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"the embedded schema '{name}' is missing.");
            using var reader = new StreamReader(stream);
            var schema = JsonSchema.FromText(reader.ReadToEnd());
            Schemas[dialect] = schema;
            return schema;
        }
    }
}