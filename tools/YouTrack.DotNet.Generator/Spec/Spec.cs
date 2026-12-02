using System.Text.Json;

namespace YouTrack.DotNet.Generator;

internal sealed class Spec
{
    /// <summary>Used when the document carries no absolute <c>servers[0].url</c>.</summary>
    public const string FallbackBaseUrl = "https://youtrack.example.com/api/";

    public Spec(JsonDocument document) => Document = document;

    /// <summary>Kept alive because every model keeps a reference into it.</summary>
    public JsonDocument Document { get; }

    public string DefaultBaseUrl { get; set; } = FallbackBaseUrl;

    /// <summary>References that name no component schema, so the emitter had to fall back.</summary>
    public HashSet<string> UntypedReferences { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The C# type a reference names, or <see langword="null"/> when it does not point at an
    /// existing component schema. The caller then falls back to <c>JsonElement</c>; the reference is
    /// remembered so the run can report it instead of emitting a type that does not exist.
    /// </summary>
    public string? TypeNameOf(string reference)
    {
        const string prefix = "#/components/schemas/";
        if (reference.StartsWith(prefix, StringComparison.Ordinal))
        {
            var name = reference[prefix.Length..]
                .Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);
            if (ByName.ContainsKey(name))
            {
                return Naming.Pascal(name);
            }
        }

        UntypedReferences.Add(reference);
        return null;
    }

    public List<SchemaInfo> Schemas { get; } = [];

    public Dictionary<string, SchemaInfo> ByName { get; } = new(StringComparer.Ordinal);

    public List<OperationInfo> Operations { get; } = [];
}