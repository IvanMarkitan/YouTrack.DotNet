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
    /// Keys whose object maps arbitrary names to component objects, so every member is a name and not a
    /// keyword: a security scheme, a parameter, a header or a response called <c>security</c> is data,
    /// while the operations inside a callback or a path item named <c>security</c> still carry real
    /// security blocks.
    /// </summary>
    private static readonly HashSet<string> ComponentMapKeys =
        new(StringComparer.Ordinal)
        {
            "securitySchemes", "parameters", "responses", "requestBodies", "headers", "links",
            "callbacks", "pathItems", "webhooks",
        };

    /// <summary>
    /// Whether a key is a specification extension. Its value is opaque — OpenAPI leaves both the shape
    /// and the meaning to whoever defined the extension — so a <c>$ref</c> beside other keys inside one
    /// is data to keep as written, not a reference to wrap, and the scan agrees with the patch.
    /// </summary>
    private static bool IsExtension(string key) => key.StartsWith("x-", StringComparison.Ordinal);

    /// <summary>Whether a key's value maps names to schemas or to component objects.</summary>
    private static bool NamesMap(string key) =>
        SchemaMapKeys.Contains(key) || ComponentMapKeys.Contains(key);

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
        ScrubSecurity(document, string.Empty, counts, warnings, redaction);
        FixDiscriminators(document, counts, warnings);
        WrapRefSiblings(document, string.Empty, counts, warnings);
        return new PatchCounts(
            counts.SecurityFixed,
            counts.CredentialsRemoved,
            counts.DiscriminatorsFixed,
            counts.RefSiblingsWrapped);
    }

    /// <summary>
    /// Reports anything a patched document should no longer contain. The walk mirrors the three repairs
    /// <see cref="Patch"/> makes but is written apart from them, so a repair that silently stops working
    /// is named instead of passing as clean; a document lint accepted carries no shape the patch
    /// declines, which is why a served document reports nothing and only a regression fills this list.
    /// </summary>
    internal static IReadOnlyList<string> FindProblems(
        JsonObject document,
        string? redactScopes = null)
    {
        var problems = new List<string>();
        FindCredentials(document, string.Empty, problems, Redaction(redactScopes));
        FindSecurityShapes(document, string.Empty, problems);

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

    /// <summary>
    /// Names the two security shapes <see cref="ScrubSecurityBlock"/> and
    /// <see cref="NormalizeRequirement"/> wrap: a <c>security</c> value written as one object and a
    /// scope list written as one string. The credential scan covers the tokens, not the containers,
    /// so without this walk a scrub that stopped wrapping would leave the scan reporting clean.
    /// </summary>
    private static void FindSecurityShapes(
        JsonNode? node,
        string where,
        List<string> problems,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, value) in item.ToList())
                {
                    if (!schemaNames && key == "security")
                    {
                        CheckSecurityValue(value, where, problems);
                        continue;
                    }

                    if (schemaNames || !PayloadKeys.Contains(key))
                    {
                        FindSecurityShapes(
                            item[key],
                            $"{where}/{key}",
                            problems,
                            !schemaNames && NamesMap(key));
                    }
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    FindSecurityShapes(array[index], $"{where}[{index}]", problems, schemaNames);
                }

                break;
        }
    }

    /// <summary>
    /// One <c>security</c> value: an object where a list of requirements belongs, or a list whose
    /// requirements are read one at a time.
    /// </summary>
    private static void CheckSecurityValue(JsonNode? value, string where, List<string> problems)
    {
        if (value is JsonObject)
        {
            problems.Add($"security written as an object at {where}/security");
            return;
        }

        if (value is not JsonArray requirements)
        {
            return;
        }

        for (var index = 0; index < requirements.Count; index++)
        {
            CheckRequirement(requirements[index], $"{where}/security[{index}]", problems);
        }
    }

    /// <summary>One requirement's scope lists: a list per scheme, never one string.</summary>
    private static void CheckRequirement(JsonNode? requirement, string where, List<string> problems)
    {
        if (requirement is not JsonObject schemes)
        {
            return;
        }

        foreach (var (scheme, scopes) in schemes)
        {
            if (scopes is not JsonArray && StringValue(scopes) is not null)
            {
                problems.Add($"scope list written as a string at {where}/{scheme}");
            }
        }
    }

    private static void ScrubSecurity(
        JsonNode? node,
        string where,
        Counters counts,
        List<string> warnings,
        Regex? redaction,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var key in item.Select(property => property.Key).ToList())
                {
                    if (!schemaNames && key == "security")
                    {
                        ScrubSecurityBlock(item, key, where, counts, warnings, redaction);
                    }
                    else if (schemaNames || !PayloadKeys.Contains(key))
                    {
                        ScrubSecurity(
                            item[key],
                            $"{where}/{key}",
                            counts,
                            warnings,
                            redaction,
                            !schemaNames && NamesMap(key));
                    }
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    ScrubSecurity(
                        array[index],
                        $"{where}[{index}]",
                        counts,
                        warnings,
                        redaction,
                        schemaNames);
                }

                break;
        }
    }

    /// <summary>
    /// Normalizes one <c>security</c> value. OpenAPI requires an array of requirement objects, so an
    /// object written in its place is the single requirement unwrapped — it still carries scopes, and a
    /// credential inside it must be scrubbed rather than skipped because the container is the wrong kind.
    /// A scalar is left as written because it names no scopes.
    /// </summary>
    private static void ScrubSecurityBlock(
        JsonObject item,
        string key,
        string where,
        Counters counts,
        List<string> warnings,
        Regex? redaction)
    {
        if (item[key] is JsonObject single)
        {
            item[key] = new JsonArray(single.DeepClone());
            counts.SecurityFixed++;
        }

        if (item[key] is not JsonArray requirements)
        {
            return;
        }

        for (var index = 0; index < requirements.Count; index++)
        {
            if (requirements[index] is JsonObject requirement)
            {
                NormalizeRequirement(
                    requirement,
                    $"{where}/{key}[{index}]",
                    counts,
                    warnings,
                    redaction);
            }
        }
    }

    /// <summary>
    /// Removes the scopes the caller's pattern names. A scope list written as the single string it
    /// holds is wrapped into the array the specification requires, so its own token is still examined.
    /// A scope that is not a string is not a scope any pattern can name, and dropping it would rewrite
    /// a hand-edited list, so it — and a list of any other shape — stays as written and is reported:
    /// the removed count then covers only the credentials the scrub actually took out.
    /// </summary>
    private static void NormalizeRequirement(
        JsonObject requirement,
        string where,
        Counters counts,
        List<string> warnings,
        Regex? redaction)
    {
        foreach (var scheme in requirement.Select(property => property.Key).ToList())
        {
            var scopes = requirement[scheme];
            if (scopes is not JsonArray)
            {
                if (StringValue(scopes) is not { } single)
                {
                    warnings.Add(
                        $"{where}/{scheme}: a scope list is neither an array nor a string; left as written");
                    continue;
                }

                scopes = new JsonArray(JsonValue.Create(single));
                counts.SecurityFixed++;
            }

            var kept = new List<JsonNode?>();
            var removed = 0;
            var malformed = 0;
            foreach (var scope in (JsonArray)scopes)
            {
                if (scope is not JsonValue value || !value.TryGetValue<string>(out var text))
                {
                    kept.Add(scope?.DeepClone());
                    malformed++;
                    continue;
                }

                if (redaction is not null && redaction.IsMatch(text))
                {
                    removed++;
                    continue;
                }

                kept.Add(JsonValue.Create(text));
            }

            if (removed > 0)
            {
                counts.CredentialsRemoved += removed;
                counts.SecurityFixed++;
            }

            if (malformed > 0)
            {
                warnings.Add($"{where}/{scheme}: a scope entry is not a string; left as written");
            }

            requirement[scheme] = new JsonArray(kept.ToArray());
        }
    }

    /// <summary>
    /// Adds the discriminator property to <c>properties</c> and to <c>required</c>. A container of the
    /// wrong kind is left as written: replacing it would drop what the author put there, and lint
    /// reports the shape before this pass runs.
    /// </summary>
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

            if (schema.ContainsKey("properties") && schema["properties"] is not JsonObject)
            {
                warnings.Add($"{name}: properties is not an object; discriminator left as written");
                continue;
            }

            if (schema.ContainsKey("required") && schema["required"] is not JsonArray)
            {
                warnings.Add($"{name}: required is not an array; discriminator left as written");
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
        Regex? redaction,
        bool schemaNames = false)
    {
        switch (node)
        {
            case JsonObject item:
                foreach (var (key, value) in item)
                {
                    if (!schemaNames && key == "security")
                    {
                        FindSecurityCredentials(value, where, problems, redaction);
                        continue;
                    }

                    if (!schemaNames && PayloadKeys.Contains(key))
                    {
                        continue;
                    }

                    FindCredentials(
                        value,
                        $"{where}/{key}",
                        problems,
                        redaction,
                        !schemaNames && NamesMap(key));
                }

                return;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    FindCredentials(array[index], $"{where}[{index}]", problems, redaction, schemaNames);
                }

                return;
        }
    }

    /// <summary>
    /// Reports a scope the caller's pattern names in a <c>security</c> value, whether it is the array the
    /// specification requires, the single requirement object the patch wraps, or the single scope string
    /// it wraps.
    /// </summary>
    private static void FindSecurityCredentials(
        JsonNode? value,
        string where,
        List<string> problems,
        Regex? redaction)
    {
        if (redaction is null)
        {
            return;
        }

        IEnumerable<JsonObject> requirements = value switch
        {
            JsonArray array => array.OfType<JsonObject>(),
            JsonObject single => [single],
            _ => [],
        };

        foreach (var (scheme, scopes) in requirements.SelectMany(requirement => requirement))
        {
            var named = scopes switch
            {
                JsonArray array => array.Any(
                    scope => StringValue(scope) is { } text && redaction.IsMatch(text)),
                _ => StringValue(scopes) is { } single && redaction.IsMatch(single),
            };

            if (named)
            {
                problems.Add($"credential still present at {where}/security -> {scheme}");
            }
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