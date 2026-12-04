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
    public static bool NamesDeprecatedModel(Spec spec, JsonElement? schema)
    {
        if (schema is not { ValueKind: JsonValueKind.Object } value)
        {
            return false;
        }

        if (SchemaTypes.Reference(value) is { } reference && spec.SchemaOf(reference)?.Deprecated == true)
        {
            return true;
        }

        if (value.TryGetProperty("allOf", out var allOf) &&
            allOf.ValueKind == JsonValueKind.Array &&
            allOf.EnumerateArray().Any(part => NamesDeprecatedModel(spec, part)))
        {
            return true;
        }

        if (spec.UnionTypeName(value) is { } union && spec.ByName.GetValueOrDefault(union)?.Deprecated == true)
        {
            return true;
        }

        return SchemaTypes.Name(value) switch
        {
            "array" => value.TryGetProperty("items", out var items) && NamesDeprecatedModel(spec, items),
            "object" => value.TryGetProperty("additionalProperties", out var additional) &&
                NamesDeprecatedModel(spec, additional),
            _ => false,
        };
    }

    /// <summary>
    /// True when the operation's signature names a model the document deprecates, so the emitted
    /// file needs the warning suppressed: the attribute is a claim about the model, not a defect in
    /// the method that carries it.
    /// </summary>
    public static bool OperationNamesDeprecatedModel(Spec spec, OperationInfo operation) =>
        NamesDeprecatedModel(spec, operation.Body?.Schema) ||
        NamesDeprecatedModel(spec, operation.Response.Schema) ||
        (operation.Body?.Model is { } body && spec.ByName.GetValueOrDefault(body)?.Deprecated == true) ||
        (operation.Response.Model is { } response && spec.ByName.GetValueOrDefault(response)?.Deprecated == true);
}