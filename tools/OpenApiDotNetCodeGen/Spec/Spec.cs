using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class Spec
{
    public Spec(JsonDocument document) => Document = document;

    /// <summary>Kept alive because every model keeps a reference into it.</summary>
    public JsonDocument Document { get; }

    /// <summary>
    /// The base URL the document supplies, or <see langword="null"/> when it supplies none and the
    /// caller gave no fallback; the run then emits relative routes with no default base URL.
    /// </summary>
    public string? DefaultBaseUrl { get; set; }

    /// <summary>References that name no component schema, so the emitter had to fall back.</summary>
    public HashSet<string> UntypedReferences { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The C# type a reference names, or <see langword="null"/> when it does not point at a
    /// component schema that becomes a class. The caller then falls back to <c>JsonElement</c>; the
    /// reference is remembered so the run can report it instead of emitting a type that does not
    /// exist. A union schema that maps to <c>JsonElement</c> is not remembered: it does exist, it
    /// simply has no class.
    /// </summary>
    public string? TypeNameOf(string reference)
    {
        if (SchemaOf(reference) is { } schema)
        {
            return schema.MapsToJsonElement || schema.IsScalarRoot ? null : Naming.Pascal(schema.Name);
        }

        UntypedReferences.Add(reference);
        return null;
    }

    /// <summary>The component schema a local reference names, or <see langword="null"/> when it names none.</summary>
    public SchemaInfo? SchemaOf(string reference)
    {
        const string prefix = "#/components/schemas/";
        if (!reference.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var name = reference[prefix.Length..]
            .Replace("~1", "/", StringComparison.Ordinal)
            .Replace("~0", "~", StringComparison.Ordinal);
        return ByName.GetValueOrDefault(name);
    }

    public List<SchemaInfo> Schemas { get; } = [];

    public Dictionary<string, SchemaInfo> ByName { get; } = new(StringComparer.Ordinal);

    public List<OperationInfo> Operations { get; } = [];
}