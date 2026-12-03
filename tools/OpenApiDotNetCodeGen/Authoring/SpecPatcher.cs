using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OpenApiDotNetCodeGen;

/// <summary>Normalizes an OpenAPI document in memory: security shapes, discriminators, `$ref` siblings.</summary>
internal static class SpecPatcher
{
    private const string SchemaRefPrefix = "#/components/schemas/";

    /// <summary>Keys whose values are literal payloads, so a <c>$ref</c> inside them is data.</summary>
    private static readonly HashSet<string> PayloadKeys =
        new(StringComparer.Ordinal) { "example", "examples", "default", "enum", "const" };

    /// <summary>
    /// Keys whose object maps arbitrary names to schemas, so every member is a schema.
    /// <c>schemas</c> is one: <c>components.schemas</c> accepts any name matching
    /// <c>^[a-zA-Z0-9.\-_]+$</c>, so a schema may be called <c>example</c> or <c>x-internal</c>.
    /// </summary>
    private static readonly HashSet<string> SchemaMapKeys =
        new(StringComparer.Ordinal)
        {
            "schemas", "properties", "patternProperties", "$defs", "definitions", "dependentSchemas",
        };

    /// <summary>
    /// Whether a key is a specification extension. Its value is opaque — OpenAPI leaves both the shape
    /// and the meaning to whoever defined the extension — so a <c>$ref</c> beside other keys inside one
    /// is data to keep as written, not a reference to wrap, and the scan agrees with the patch.
    /// </summary>
    private static bool IsExtension(string key) => key.StartsWith("x-", StringComparison.Ordinal);

    /// <summary>Counters for the fixes one patch run applied.</summary>
    internal sealed record PatchCounts(
        int SecurityFixed,
        int CredentialsRemoved,
        int DiscriminatorsFixed,
        int RefSiblingsWrapped);

    /// <summary>
    /// Applies the security-shape, discriminator and <c>$ref</c> fixes in place. A scope value is
    /// removed only when <paramref name="redactScopes"/> matches it, so the pattern that recognizes
    /// a token stays with the product that issued it.
    /// </summary>
    internal static PatchCounts Patch(
        JsonObject document,
        List<string> warnings,
        string? redactScopes = null)
    {
        var redaction = Redaction(redactScopes);
        var counts = new Counters();
        ScrubSecurity(document, string.Empty, counts, redaction);
        FixDiscriminators(document, counts, warnings);
        WrapRefSiblings(document, string.Empty, counts, warnings);
        return new PatchCounts(
            counts.SecurityFixed,
            counts.CredentialsRemoved,
            counts.DiscriminatorsFixed,
            counts.RefSiblingsWrapped);
    }

    /// <summary>Reports anything a patched document should no longer contain.</summary>
    internal static IReadOnlyList<string> FindProblems(
        JsonObject document,
        string? redactScopes = null)
    {
        var problems = new List<string>();
        FindCredentials(document, string.Empty, problems, Redaction(redactScopes));

        if (document["components"] is JsonObject components &&
            components["schemas"] is JsonObject schemas)
        {
            foreach (var (name, node) in schemas)
            {
                if (node is not JsonObject schema ||
                    schema["discriminator"] is not JsonObject discriminator ||
                    StringValue(discriminator["propertyName"]) is not { Length: > 0 } property)
                {
                    continue;
                }

                if (schema["required"] is not JsonArray required || !Contains(required, property))
                {
                    problems.Add($"{name}: '{property}' missing from required");
                }
            }
        }

        FindRefSiblings(document, string.Empty, problems);
        return problems;
    }

    /// <summary>Compiles the caller's scope pattern; null or blank removes nothing.</summary>
    private static Regex? Redaction(string? pattern) =>
        string.IsNullOrWhiteSpace(pattern) ? null : new Regex(pattern, RegexOptions.Compiled);

    private static void ScrubSecurity(JsonNode? node, string where, Counters counts, Regex? redaction)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var key in item.Select(property => property.Key).ToList())
                {
                    if (key == "security" && item[key] is JsonArray requirements)
                    {
                        for (var index = 0; index < requirements.Count; index++)
                        {
                            if (requirements[index] is JsonObject requirement)
                            {
                                NormalizeRequirement(requirement, counts, redaction);
                            }
                        }
                    }
                    else
                    {
                        ScrubSecurity(item[key], $"{where}/{key}", counts, redaction);
                    }
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    ScrubSecurity(array[index], $"{where}[{index}]", counts, redaction);
                }

                break;
        }
    }

    private static void NormalizeRequirement(
        JsonObject requirement,
        Counters counts,
        Regex? redaction)
    {
        foreach (var scheme in requirement.Select(property => property.Key).ToList())
        {
            if (requirement[scheme] is not JsonArray scopes)
            {
                counts.SecurityFixed++;
                requirement[scheme] = new JsonArray();
                continue;
            }

            var kept = new List<JsonNode?>();
            foreach (var scope in scopes)
            {
                // A scope that is not a string is not OpenAPI, and one the caller's pattern names is
                // a credential the product wants out of the document.
                if (scope is JsonValue value &&
                    value.TryGetValue<string>(out var text) &&
                    (redaction is null || !redaction.IsMatch(text)))
                {
                    kept.Add(JsonValue.Create(text));
                }
            }

            var removed = scopes.Count - kept.Count;
            if (removed > 0)
            {
                counts.CredentialsRemoved += removed;
                counts.SecurityFixed++;
            }

            requirement[scheme] = new JsonArray(kept.ToArray());
        }
    }

    private static void FixDiscriminators(JsonObject document, Counters counts, List<string> warnings)
    {
        if (document["components"] is not JsonObject components ||
            components["schemas"] is not JsonObject schemas)
        {
            return;
        }

        foreach (var (name, node) in schemas)
        {
            if (node is not JsonObject schema ||
                schema["discriminator"] is not JsonObject discriminator)
            {
                continue;
            }

            var property = StringValue(discriminator["propertyName"]);
            if (string.IsNullOrEmpty(property))
            {
                warnings.Add($"{name}: discriminator has no propertyName");
                continue;
            }

            if (schema["properties"] is not JsonObject properties)
            {
                properties = new JsonObject();
                schema["properties"] = properties;
            }

            if (!properties.ContainsKey(property))
            {
                properties[property] = new JsonObject { ["type"] = "string" };
                warnings.Add($"{name}: added missing discriminator property '{property}'");
            }

            if (schema["required"] is not JsonArray required)
            {
                schema["required"] = new JsonArray(JsonValue.Create(property));
                counts.DiscriminatorsFixed++;
            }
            else if (!Contains(required, property))
            {
                required.Add(JsonValue.Create(property));
                counts.DiscriminatorsFixed++;
            }
        }
    }

    private static void WrapRefSiblings(
        JsonNode? node,
        string path,
        Counters counts,
        List<string> warnings,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, value) in item.ToList())
                {
                    if (!schemaNames && (PayloadKeys.Contains(key) || IsExtension(key)))
                    {
                        continue;
                    }

                    WrapRefSiblings(
                        value,
                        $"{path}/{key}",
                        counts,
                        warnings,
                        !schemaNames && SchemaMapKeys.Contains(key));
                }

                if (StringValue(item["$ref"]) is not { } reference || item.Count == 1)
                {
                    return;
                }

                if (!reference.StartsWith(SchemaRefPrefix, StringComparison.Ordinal))
                {
                    warnings.Add($"{path}: left non-schema $ref with siblings untouched");
                    return;
                }

                var siblings = item
                    .Where(property => property.Key is not ("$ref" or "allOf"))
                    .Select(property => (property.Key, property.Value))
                    .ToList();
                var existing = item["allOf"];

                item.Clear();
                var entries = new JsonArray(new JsonObject { ["$ref"] = reference });
                if (existing is JsonArray allOf)
                {
                    while (allOf.Count > 0)
                    {
                        var entry = allOf[0];
                        allOf.RemoveAt(0);
                        entries.Add(entry);
                    }
                }

                item["allOf"] = entries;
                foreach (var (key, value) in siblings)
                {
                    item[key] = value;
                }

                // allOf must be an array of schemas, so a non-array value is not a composition to
                // fold in; dropping it is what keeps the reference, which is the part that matters.
                if (existing is not null and not JsonArray)
                {
                    warnings.Add($"{path}: non-array allOf dropped to wrap the $ref");
                }

                counts.RefSiblingsWrapped++;
                return;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    WrapRefSiblings(array[index], $"{path}[{index}]", counts, warnings, schemaNames);
                }

                return;
        }
    }

    private static void FindCredentials(
        JsonNode? node,
        string where,
        List<string> problems,
        Regex? redaction)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, value) in item)
                {
                    if (key == "security" && value is JsonArray requirements)
                    {
                        foreach (var requirement in requirements.OfType<JsonObject>())
                        {
                            foreach (var (scheme, scopes) in requirement)
                            {
                                if (redaction is not null &&
                                    scopes is JsonArray array &&
                                    array.Any(scope =>
                                        StringValue(scope) is { } text && redaction.IsMatch(text)))
                                {
                                    problems.Add($"credential still present at {where}/security -> {scheme}");
                                }
                            }
                        }
                    }
                    else
                    {
                        FindCredentials(value, $"{where}/{key}", problems, redaction);
                    }
                }

                return;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    FindCredentials(array[index], $"{where}[{index}]", problems, redaction);
                }

                return;
        }
    }

    private static void FindRefSiblings(
        JsonNode? node,
        string path,
        List<string> problems,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                if (StringValue(item["$ref"]) is { } reference &&
                    item.Count > 1 &&
                    reference.StartsWith(SchemaRefPrefix, StringComparison.Ordinal))
                {
                    problems.Add($"$ref with siblings at {path}");
                }

                foreach (var (key, value) in item)
                {
                    if (!schemaNames && (PayloadKeys.Contains(key) || IsExtension(key)))
                    {
                        continue;
                    }

                    FindRefSiblings(
                        value,
                        $"{path}/{key}",
                        problems,
                        !schemaNames && SchemaMapKeys.Contains(key));
                }

                return;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    FindRefSiblings(array[index], $"{path}[{index}]", problems, schemaNames);
                }

                return;
        }
    }

    private static string? StringValue(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool Contains(JsonArray array, string value) =>
        array.Any(item => StringValue(item) == value);

    private sealed class Counters
    {
        public int SecurityFixed;
        public int CredentialsRemoved;
        public int DiscriminatorsFixed;
        public int RefSiblingsWrapped;
    }
}