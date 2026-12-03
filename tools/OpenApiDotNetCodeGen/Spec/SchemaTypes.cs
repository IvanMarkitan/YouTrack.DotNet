using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Reads the JSON Schema <c>type</c> keyword. OpenAPI 3.0 spells it as one string and marks
/// nullability with <c>nullable</c>; 3.1 (JSON Schema 2020-12) also allows an array of type
/// names such as <c>["string", "null"]</c> and drops <c>nullable</c>.
/// </summary>
internal static class SchemaTypes
{
    /// <summary>
    /// The single type name the schema declares, or <see langword="null"/> when it declares none
    /// or unions more than one non-null type.
    /// </summary>
    public static string? Name(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("type", out var type))
        {
            return null;
        }

        if (type.ValueKind == JsonValueKind.String)
        {
            return type.GetString();
        }

        if (type.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string? only = null;
        foreach (var entry in type.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String ||
                entry.GetString() is not { } name ||
                name == "null")
            {
                continue;
            }

            if (only is not null && only != name)
            {
                return null;
            }

            only = name;
        }

        return only;
    }

    /// <summary>
    /// True when the schema is a union rather than one shape: it carries <c>oneOf</c> or
    /// <c>anyOf</c>, or its <c>type</c> array names more than one non-null type. Matches the
    /// constructs <see cref="SpecLint"/> reports as mapping to <c>JsonElement</c>.
    /// </summary>
    public static bool IsUnion(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        (schema.TryGetProperty("oneOf", out _) ||
            schema.TryGetProperty("anyOf", out _) ||
            DistinctNames(schema).Count > 1);

    private static HashSet<string> DistinctNames(JsonElement schema)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!schema.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.Array)
        {
            return names;
        }

        foreach (var entry in type.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String &&
                entry.GetString() is { } name &&
                name != "null")
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>
    /// True when a schema's own value may be null, whether it is spelled as a 3.1 <c>type</c> array
    /// naming <c>null</c> or as 3.0's <c>nullable</c> flag. A 3.1 document has the flag rewritten
    /// before the loader reads it, but a 3.0 document keeps it, so both are read here.
    /// </summary>
    public static bool Nullable(JsonElement schema) =>
        AllowsNull(schema) ||
        (schema.ValueKind == JsonValueKind.Object &&
            schema.TryGetProperty("nullable", out var flag) &&
            flag.ValueKind == JsonValueKind.True);

    /// <summary>True when a 3.1 <c>type</c> array lists <c>null</c> next to the real type.</summary>
    public static bool AllowsNull(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("type", out var type) &&
        type.ValueKind == JsonValueKind.Array &&
        type.EnumerateArray().Any(static entry =>
            entry.ValueKind == JsonValueKind.String && entry.GetString() == "null");

    /// <summary>
    /// The component schema a position names: its own <c>$ref</c>, otherwise the first <c>allOf</c>
    /// part that carries one. The patch moves a <c>$ref</c> written beside other keywords into
    /// <c>allOf[0]</c>, so a reader that looked only for the keyword at the position would stop
    /// seeing the reference as soon as the document was made 3.0-conformant, and would type the
    /// position as <c>JsonElement</c> where the same pointer without a sibling names the model.
    /// </summary>
    public static string? Reference(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (schema.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String)
        {
            return reference.GetString();
        }

        if (!schema.TryGetProperty("allOf", out var allOf) ||
            allOf.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var part in allOf.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.Object &&
                part.TryGetProperty("$ref", out var composed) &&
                composed.ValueKind == JsonValueKind.String)
            {
                return composed.GetString();
            }
        }

        return null;
    }

    /// <summary>
    /// True when the schema declares raw bytes: a string with <c>format: binary</c>. OpenAPI
    /// leaves the media type free for such a payload, so <c>image/png</c> and
    /// <c>application/pdf</c> describe bytes as much as <c>application/octet-stream</c> does.
    /// <c>format: byte</c> is base64 text rather than raw bytes, and a schema of another type
    /// cannot be binary.
    /// </summary>
    public static bool IsBinary(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("format", out var format) ||
            format.ValueKind != JsonValueKind.String ||
            format.GetString() != "binary")
        {
            return false;
        }

        return Name(schema) is null or "string";
    }
}