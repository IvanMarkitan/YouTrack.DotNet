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

    /// <summary>
    /// References that name no component schema: a type position writes <c>JsonElement</c> for one,
    /// and a further <c>allOf</c> base is reported instead of inheriting what it names.
    /// </summary>
    public HashSet<string> UntypedReferences { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The C# type a reference names, or <see langword="null"/> when it does not point at a
    /// component schema that becomes a class. A caller that types a member then falls back to
    /// <c>JsonElement</c>, and either way the reference is remembered so the run can report it
    /// instead of emitting a type that does not exist. A union schema that maps to
    /// <c>JsonElement</c> is not remembered: it does exist, it simply has no class — unless its
    /// members are the subtypes of one discriminated base, which it is then typed as.
    /// </summary>
    public string? TypeNameOf(string reference) =>
        SchemaIndex.TypeNameOf(ByName, ByPointer, reference, UntypedReferences);

    /// <summary>
    /// The class a union is typed as, or <see langword="null"/> when no class can carry it; see
    /// <see cref="SchemaIndex.UnionBase"/> for the rule. An unresolved member reference is
    /// remembered in <see cref="UntypedReferences"/>.
    /// </summary>
    public SchemaInfo? UnionBase(JsonElement union) =>
        SchemaIndex.UnionBase(ByName, ByPointer, union, UntypedReferences);

    /// <summary>The class name <see cref="UnionBase"/> answers, for a caller that types a member.</summary>
    public string? UnionTypeName(JsonElement union) =>
        SchemaIndex.UnionTypeName(ByName, ByPointer, union, UntypedReferences);

    /// <summary>
    /// The schema a local reference names, or <see langword="null"/> when it names none: a
    /// component schema by its name, and a <c>$defs</c> member by the pointer the document writes
    /// to reach it.
    /// </summary>
    public SchemaInfo? SchemaOf(string reference) =>
        SchemaIndex.Of(ByName, ByPointer, reference);

    public List<SchemaInfo> Schemas { get; } = [];

    public Dictionary<string, SchemaInfo> ByName { get; } = new(StringComparer.Ordinal);

    /// <summary>The model a <c>$defs</c> member became, keyed by the pointer that reaches it.</summary>
    public Dictionary<string, SchemaInfo> ByPointer { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The schemes <c>components.securitySchemes</c> declares, keyed by the name a
    /// <c>security</c> requirement reaches them by. A requirement that names another key names
    /// nothing the document declares.
    /// </summary>
    public Dictionary<string, SecurityScheme> SecuritySchemes { get; } = new(StringComparer.Ordinal);

    public List<OperationInfo> Operations { get; } = [];
}
