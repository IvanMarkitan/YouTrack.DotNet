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
    public string? TypeNameOf(string reference)
    {
        if (SchemaOf(reference) is { } schema)
        {
            return schema.Root switch
            {
                SchemaRoot.Union => UnionTypeName(schema.Shape),
                SchemaRoot.Class => Naming.Pascal(schema.Name),
                _ => null,
            };
        }

        UntypedReferences.Add(reference);
        return null;
    }

    /// <summary>
    /// The class a union is typed as, or <see langword="null"/> when no class can carry it. A
    /// union whose members are all references into one discriminated hierarchy names that base:
    /// the generated converter already reads the discriminator property and builds the subtype,
    /// so the value is representable and nothing maps to <c>JsonElement</c>. A union of inline
    /// schemas, of schemas in unrelated hierarchies, or of a hierarchy whose base carries no
    /// discriminator cannot be told apart on the wire and stays <c>JsonElement</c>. A member that
    /// names a reference this loader does not resolve is remembered like any other untyped
    /// reference, so a <c>$defs</c> container the walk never read is reported rather than silently
    /// mapping the whole union to raw JSON.
    /// </summary>
    public SchemaInfo? UnionBase(JsonElement union)
    {
        if (union.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        JsonElement members;
        if (!union.TryGetProperty("oneOf", out members) &&
            !union.TryGetProperty("anyOf", out members))
        {
            return null;
        }

        if (members.ValueKind != JsonValueKind.Array || members.GetArrayLength() == 0)
        {
            return null;
        }

        List<SchemaInfo>? common = null;
        var unresolved = 0;
        foreach (var member in members.EnumerateArray())
        {
            if (SchemaTypes.Reference(member) is not { } reference)
            {
                return null;
            }

            if (SchemaOf(reference) is not { } target)
            {
                UntypedReferences.Add(reference);
                unresolved++;
                continue;
            }

            var candidates = Lineage(target)
                .Where(static schema => schema.DiscriminatorProperty is { Length: > 0 })
                .ToList();
            common = common is null
                ? candidates
                : common.Where(candidate => candidates.Contains(candidate)).ToList();
            if (common.Count == 0)
            {
                return null;
            }
        }

        if (unresolved > 0)
        {
            return null;
        }

        // The common ancestors form one chain, so the nearest is the most specific base that still
        // holds every member.
        var root = common!.OrderByDescending(Depth).First();
        return root.Root is SchemaRoot.Class ? root : null;
    }

    /// <summary>The class name <see cref="UnionBase"/> answers, for a caller that types a member.</summary>
    public string? UnionTypeName(JsonElement union) =>
        UnionBase(union) is { } schema ? Naming.Pascal(schema.Name) : null;

    /// <summary>The schema and its bases, nearest first.</summary>
    private List<SchemaInfo> Lineage(SchemaInfo schema)
    {
        var chain = new List<SchemaInfo> { schema };
        var seen = new HashSet<string>(StringComparer.Ordinal) { schema.Name };
        var current = schema;
        while (current.BaseName is not null &&
            ByName.GetValueOrDefault(current.BaseName) is { } parent &&
            seen.Add(parent.Name))
        {
            chain.Add(parent);
            current = parent;
        }

        return chain;
    }

    private int Depth(SchemaInfo schema)
    {
        var depth = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal) { schema.Name };
        var current = schema;
        while (current.BaseName is not null &&
            ByName.GetValueOrDefault(current.BaseName) is { } parent &&
            seen.Add(parent.Name))
        {
            depth++;
            current = parent;
        }

        return depth;
    }

    /// <summary>
    /// The schema a local reference names, or <see langword="null"/> when it names none: a
    /// component schema by its name, and a <c>$defs</c> member by the pointer the document writes
    /// to reach it. A <c>$defs</c> member is not a component, so it has no place in
    /// <see cref="ByName"/>; the pointer is the only link between the two.
    /// </summary>
    public SchemaInfo? SchemaOf(string reference)
    {
        const string prefix = "#/components/schemas/";
        if (reference.StartsWith(prefix, StringComparison.Ordinal))
        {
            var name = reference[prefix.Length..]
                .Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);
            if (ByName.GetValueOrDefault(name) is { } component)
            {
                return component;
            }
        }

        return ByPointer.GetValueOrDefault(reference);
    }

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
