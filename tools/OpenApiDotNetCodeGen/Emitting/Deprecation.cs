using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The attribute a member the document marks <c>deprecated</c> carries, and the check that tells an
/// emitted file from one that names an obsolete model.
/// </summary>
internal static class Deprecation
{
    public const string Attribute = "[Obsolete(\"Deprecated by the OpenAPI document.\")]";

    /// <summary>
    /// True when <paramref name="schema"/> is, or carries, a model the document deprecates. Only a
    /// model is obsolete in C#: a shape emitted as <c>JsonElement</c> or a scalar has no attribute
    /// to warn about.
    /// </summary>
    public static bool NamesDeprecatedModel(DocumentPlan plan, JsonElement? schema)
    {
        if (schema is not { ValueKind: JsonValueKind.Object } value)
        {
            return false;
        }

        if (SchemaTypes.Reference(value) is { } reference && plan.SchemaOf(reference)?.Deprecated == true)
        {
            return true;
        }

        if (value.TryGetProperty("allOf", out var allOf) &&
            allOf.ValueKind == JsonValueKind.Array &&
            allOf.EnumerateArray().Any(part => NamesDeprecatedModel(plan, part)))
        {
            return true;
        }

        if (plan.UnionTypeName(value) is { } union && plan.ByName.GetValueOrDefault(union)?.Deprecated == true)
        {
            return true;
        }

        // A map's values are named by `patternProperties` or `additionalProperties`, and a map the
        // document leaves untyped is still one.
        var mapNamesDeprecated = (value.TryGetProperty("additionalProperties", out var additional) &&
                NamesDeprecatedModel(plan, additional)) ||
            (value.TryGetProperty("patternProperties", out var patterns) &&
                patterns.ValueKind == JsonValueKind.Object &&
                patterns.EnumerateObject().Any(pattern => NamesDeprecatedModel(plan, pattern.Value)));

        return SchemaTypes.Name(value) switch
        {
            "array" => value.TryGetProperty("items", out var items) && NamesDeprecatedModel(plan, items),
            null or "object" => mapNamesDeprecated,
            _ => false,
        };
    }

    /// <summary>
    /// True when the operation's signature names a model the document deprecates, so the emitted
    /// file needs the warning suppressed: the attribute is a claim about the model, not a defect in
    /// the method that carries it.
    /// </summary>
    public static bool OperationNamesDeprecatedModel(DocumentPlan plan, OperationInfo operation) =>
        NamesDeprecatedModel(plan, operation.Body?.Schema) ||
        NamesDeprecatedModel(plan, operation.Response.Schema) ||
        (operation.Body?.Model is { } body && plan.ByName.GetValueOrDefault(body)?.Deprecated == true) ||
        (operation.Response.Model is { } response && plan.ByName.GetValueOrDefault(response)?.Deprecated == true);
}
