using System.Text.Json;

namespace YouTrack.DotNet.Generator;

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

    /// <summary>True when a 3.1 <c>type</c> array lists <c>null</c> next to the real type.</summary>
    public static bool AllowsNull(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("type", out var type) &&
        type.ValueKind == JsonValueKind.Array &&
        type.EnumerateArray().Any(static entry =>
            entry.ValueKind == JsonValueKind.String && entry.GetString() == "null");
}