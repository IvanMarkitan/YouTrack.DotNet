using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Resolves a reference the way typing a position needs it resolved: the schema it names, the class
/// that schema is typed as, and the base a union is carried by. It reads the collections a load
/// filled, so the loader — which resolves bases before a plan exists — and the plan that emission
/// reads both follow one set of rules.
/// </summary>
internal static class SchemaIndex
{
    private const string ComponentPrefix = "#/components/schemas/";

    /// <summary>
    /// The schema a local reference names, or <see langword="null"/> when it names none: a
    /// component schema by its name, and a <c>$defs</c> member by the pointer the document writes
    /// to reach it. A <c>$defs</c> member is not a component, so it has no place in
    /// <paramref name="byName"/>; the pointer is the only link between the two.
    /// </summary>
    public static SchemaInfo? Of(
        IReadOnlyDictionary<string, SchemaInfo> byName,
        IReadOnlyDictionary<string, SchemaInfo> byPointer,
        string reference)
    {
        if (reference.StartsWith(ComponentPrefix, StringComparison.Ordinal))
        {
            var name = reference[ComponentPrefix.Length..]
                .Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);
            if (byName.GetValueOrDefault(name) is { } component)
            {
                return component;
            }
        }

        return byPointer.GetValueOrDefault(reference);
    }

    /// <summary>
    /// The C# type a reference names, or <see langword="null"/> when it does not point at a
    /// component schema that becomes a class. A caller that types a member then falls back to
    /// <c>JsonElement</c>, and either way the reference is remembered in
    /// <paramref name="untyped"/> so the run can report it instead of emitting a type that does not
    /// exist. A union schema that maps to <c>JsonElement</c> is not remembered: it does exist, it
    /// simply has no class — unless its members are the subtypes of one discriminated base, which
    /// it is then typed as.
    /// </summary>
    public static string? TypeNameOf(
        IReadOnlyDictionary<string, SchemaInfo> byName,
        IReadOnlyDictionary<string, SchemaInfo> byPointer,
        string reference,
        ISet<string> untyped)
    {
        if (Of(byName, byPointer, reference) is { } schema)
        {
            return schema.Root switch
            {
                SchemaRoot.Union => UnionTypeName(byName, byPointer, schema.Shape, untyped),
                SchemaRoot.Class or SchemaRoot.Tuple => Naming.Pascal(schema.Name),
                _ => null,
            };
        }

        untyped.Add(reference);
        return null;
    }

    /// <summary>The class name <see cref="UnionBase"/> answers, for a caller that types a member.</summary>
    public static string? UnionTypeName(
        IReadOnlyDictionary<string, SchemaInfo> byName,
        IReadOnlyDictionary<string, SchemaInfo> byPointer,
        JsonElement union,
        ISet<string> untyped) =>
        UnionBase(byName, byPointer, union, untyped) is { } schema ? Naming.Pascal(schema.Name) : null;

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
    public static SchemaInfo? UnionBase(
        IReadOnlyDictionary<string, SchemaInfo> byName,
        IReadOnlyDictionary<string, SchemaInfo> byPointer,
        JsonElement union,
        ISet<string> untyped)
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

        // Every member has to name a schema: an inline member cannot be told apart on the wire.
        var named = members.EnumerateArray()
            .Select(static member => SchemaTypes.Reference(member))
            .ToList();
        if (named.Any(static reference => reference is null))
        {
            return null;
        }

        var targets = named
            .Select(reference => Of(byName, byPointer, reference!))
            .ToList();
        var unresolved = named
            .Where((_, index) => targets[index] is null)
            .Select(static reference => reference!)
            .ToList();
        untyped.UnionWith(unresolved);
        if (unresolved.Count > 0)
        {
            return null;
        }

        // Each member's discriminated ancestors; the nearest one every member shares carries the
        // union, because the common ancestors form one chain.
        var common = targets
            .Select(target => Lineage(byName, target!)
                .Where(static schema => schema.DiscriminatorProperty is { Length: > 0 })
                .ToList())
            .Aggregate((left, right) => left.Where(candidate => right.Contains(candidate)).ToList());
        if (common.Count == 0)
        {
            return null;
        }

        var root = common.OrderByDescending(schema => Depth(byName, schema)).First();
        return root.Root is SchemaRoot.Class ? root : null;
    }

    /// <summary>The schema and its bases, nearest first.</summary>
    private static List<SchemaInfo> Lineage(
        IReadOnlyDictionary<string, SchemaInfo> byName,
        SchemaInfo schema) =>
        [schema, .. Ancestors(byName, schema, new HashSet<string>(StringComparer.Ordinal) { schema.Name })];

    /// <summary>
    /// The base chain below <paramref name="schema"/>, nearest first. A name already on the chain
    /// ends the walk, so a document whose bases close a cycle still answers instead of spinning.
    /// </summary>
    private static IEnumerable<SchemaInfo> Ancestors(
        IReadOnlyDictionary<string, SchemaInfo> byName,
        SchemaInfo schema,
        HashSet<string> seen)
    {
        if (schema.BaseName is null ||
            byName.GetValueOrDefault(schema.BaseName) is not { } parent ||
            !seen.Add(parent.Name))
        {
            return [];
        }

        return [parent, .. Ancestors(byName, parent, seen)];
    }

    private static int Depth(IReadOnlyDictionary<string, SchemaInfo> byName, SchemaInfo schema) =>
        Ancestors(byName, schema, new HashSet<string>(StringComparer.Ordinal) { schema.Name }).Count();
}
