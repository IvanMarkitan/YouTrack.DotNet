using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Pointer;
using Json.Schema;

namespace OpenApiDotNetCodeGen;

/// <summary>One place where a document stops matching the official OpenAPI JSON Schema.</summary>
public sealed record SchemaFinding(string Location, string Message);

/// <summary>
/// Validates a document against the JSON Schema published with its OpenAPI version, so the
/// generator's input contract is the specification's contract and not a local approximation.
/// The schemas are embedded from spec.openapis.org; see <c>tools/vendor_openapi_schemas.py</c>.
/// </summary>
internal static class SpecSchemaValidator
{
    private const string Fallback = "the document does not match the official schema";

    // The official schemas offer most objects as a union of the real shape and a $ref to one, so
    // a branch that fails only by asking for "$ref" is an alternative the author did not take.
    private const string MissingReference = "Required properties [\"$ref\"] are not present";

    private static readonly Dictionary<string, JsonSchema> Schemas = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    // Keywords whose message repeats that a nested value failed. The nested value reports itself,
    // and an ancestor line at the same place would be a second finding for one mistake.
    private static readonly HashSet<string> Summaries = new(StringComparer.Ordinal)
    {
        "allOf", "properties", "items", "prefixItems", "patternProperties", "contains",
        "dependentSchemas", "if", "$ref",
    };

    // One finding per location should carry the message a reader can act on, so `required` and
    // `type` win over a keyword that describes a shape instead of the defect.
    private static readonly string[] Rank =
    [
        "required", "type", "enum", "const", "uniqueItems", "pattern", "format",
        "additionalProperties", "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum",
        "minLength", "maxLength", "minItems", "maxItems", "minProperties", "maxProperties",
        "multipleOf", "dependentRequired",
    ];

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
            OutputFormat = OutputFormat.Hierarchical,
            RequireFormatValidation = false,
        });

        if (result.IsValid)
        {
            return [];
        }

        var findings = Locations(Collect(result));
        if (findings.Count == 0)
        {
            return [new SchemaFinding("#", Fallback)];
        }

        // A failed union also reports its branches at the root. Once a specific location exists,
        // the root alternatives only add noise.
        var specific = findings.Where(finding => finding.Location != "#").ToList();
        return specific.Count > 0 ? specific : findings;
    }

    /// <summary>
    /// Turns one evaluation node into findings. A leaf speaks for itself, a failing union picks
    /// the branch that blames the value it was given, and everything else descends.
    /// </summary>
    private static List<SchemaFinding> Collect(EvaluationResults node)
    {
        var findings = new List<SchemaFinding>();
        if (node.IsValid)
        {
            return findings;
        }

        var location = Location(node.InstanceLocation);
        if (node.Errors is not null && node.Errors.TryGetValue("not", out var not))
        {
            // A `not` reports the errors of a schema the value did match, so the message is
            // inverted and its children describe the value that is not the one being complained
            // about. The keyword itself is the finding.
            findings.Add(new SchemaFinding(location, Message("not", not)));
            return findings;
        }

        var own = Ranked(node);
        var children = (node.Details ?? []).Where(child => !child.IsValid).ToList();
        var branch = Branch(node);

        if (children.Count == 0)
        {
            findings.Add(new SchemaFinding(location, own.Count > 0 ? own[0] : branch ?? Fallback));
            return findings;
        }

        if (own.Count > 0)
        {
            findings.Add(new SchemaFinding(location, own[0]));
        }
        else if (branch is not null)
        {
            var nested = children.SelectMany(Collect).ToList();
            if (nested.Exists(finding => finding.Location == location))
            {
                // The union failed because of the value it was handed, without a nested place to
                // blame. Its own message is the finding; the branch messages are alternatives.
                return [new SchemaFinding(location, branch)];
            }

            return nested;
        }

        foreach (var child in children)
        {
            findings.AddRange(Collect(child));
        }

        return findings;
    }

    /// <summary>The messages at this node worth reporting, most actionable first.</summary>
    private static List<string> Ranked(EvaluationResults node)
    {
        if (node.Errors is null)
        {
            return [];
        }

        return node.Errors
            .Where(error => !Summaries.Contains(error.Key) && !IsBranch(error.Key))
            .Where(error => !(error.Key == "required" && error.Value == MissingReference))
            .OrderBy(error => RankOf(error.Key))
            .Select(error => Message(error.Key, error.Value))
            .ToList();
    }

    /// <summary>The message of a union this node failed, or <see langword="null"/>.</summary>
    private static string? Branch(EvaluationResults node)
    {
        if (node.Errors is null)
        {
            return null;
        }

        if (node.Errors.TryGetValue("oneOf", out var oneOf))
        {
            return Message("oneOf", oneOf);
        }

        return node.Errors.TryGetValue("anyOf", out var anyOf) ? Message("anyOf", anyOf) : null;
    }

    private static bool IsBranch(string keyword) =>
        keyword is "oneOf" or "anyOf" or "not";

    private static int RankOf(string keyword)
    {
        var rank = Array.IndexOf(Rank, keyword);
        return rank < 0 ? int.MaxValue : rank;
    }

    private static string Message(string keyword, string message) => $"{keyword}: {message}";

    private static string Location(JsonPointer pointer)
    {
        var text = pointer.ToString();
        return text.Length == 0 ? "#" : "#" + text;
    }

    /// <summary>Keeps one finding per location, the first one, so a mistake is reported once.</summary>
    private static List<SchemaFinding> Locations(List<SchemaFinding> findings)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return findings.Where(finding => seen.Add(finding.Location)).ToList();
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