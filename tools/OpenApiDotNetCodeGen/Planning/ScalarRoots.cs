using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The type each component root that writes no class of its own is carried by. A root declaring a
/// scalar, an array, a map, an enum or a boolean schema names that type, so a reference to it reads
/// the root's name instead of re-typing the shape at every use site. The name is the root's own, so
/// the properties that read it and the file that declares it cannot disagree; a root whose values
/// are carried as content, or narrowed by a keyword a name cannot restate, stays by shape.
/// </summary>
internal sealed class ScalarRoots
{
    private readonly HashSet<string> _noted = new(StringComparer.Ordinal);
    private readonly Queue<SchemaInfo> _pending = new();
    private readonly List<SchemaInfo> _written = [];

    private ScalarRoots(IReadOnlyList<SchemaInfo> roots) => Roots = roots;

    /// <summary>Reads the roots that write no class, in the order the document declares them.</summary>
    public static ScalarRoots Of(IReadOnlyList<SchemaInfo> schemas) =>
        new(schemas.Where(static schema => schema.Root is SchemaRoot.Scalar).ToList());

    /// <summary>The roots that write no class, in the order the document declares them.</summary>
    public IReadOnlyList<SchemaInfo> Roots { get; }

    /// <summary>
    /// The roots a file has been written for, in the order they were noted, so the serializer
    /// context registers the types the document actually references.
    /// </summary>
    public IReadOnlyList<SchemaInfo> Written => _written;

    /// <summary>
    /// The type a reference to <paramref name="root"/> is typed as, noted so the file that declares
    /// it is written, or <see langword="null"/> when the root keeps its shape.
    /// </summary>
    public string? Note(SchemaInfo root)
    {
        if (KindOf(root) is null)
        {
            return null;
        }

        var name = Naming.Pascal(root.Name);
        if (_noted.Add(name))
        {
            _pending.Enqueue(root);
        }

        return name;
    }

    /// <summary>
    /// The next noted root no file carries yet, in the order the positions noted it, or
    /// <see langword="null"/> when every noted root is written. Writing one root's type can name
    /// another, so the emitter asks again until the queue is empty.
    /// </summary>
    public SchemaInfo? Take()
    {
        if (_pending.Count == 0)
        {
            return null;
        }

        var root = _pending.Dequeue();
        _written.Add(root);
        return root;
    }

    /// <summary>
    /// The keywords that narrow the values a root admits in a way no name of their own can restate:
    /// a pinned value, a length, a pattern, a format, a bound, an arity or a key rule. A root that
    /// carries one keeps its shape, so the attribute or remark the keyword becomes still reaches
    /// the member it constrains; only a root the document leaves open is carried by its own name.
    /// </summary>
    private static readonly HashSet<string> Narrowing = new(StringComparer.Ordinal)
    {
        "const",
        "enum",
        "minLength",
        "maxLength",
        "pattern",
        "format",
        "minimum",
        "maximum",
        "exclusiveMinimum",
        "exclusiveMaximum",
        "multipleOf",
        "minItems",
        "maxItems",
        "uniqueItems",
        "contains",
        "minContains",
        "maxContains",
        "minProperties",
        "maxProperties",
        "propertyNames",
        "not",
        "if",
        "then",
        "else",
        "dependentRequired",
        "dependentSchemas",
    };

    /// <summary>
    /// How the root's values are carried, or <see langword="null"/> when the root keeps its shape:
    /// a base64 text or a binary media type is read and written as content rather than as JSON, and
    /// a root the document narrows keeps the attribute or remark the keyword becomes.
    /// </summary>
    public static ScalarRootKind? KindOf(SchemaInfo root)
    {
        if (SchemaTyper.CarriesContent(root.Shape))
        {
            return null;
        }

        if (root.Shape.ValueKind != JsonValueKind.Object)
        {
            // A boolean schema admits every value or none, so the root is a documented raw value.
            return ScalarRootKind.Value;
        }

        // An enum is named before the narrowing test, because the members the enum declares restate
        // the texts the document lists; an enum of mixed values is not one C# can spell.
        if (IsTextEnum(root.Shape))
        {
            return ScalarRootKind.Enumeration;
        }

        return Narrows(root.Shape) ? null : ScalarRootKind.Value;
    }

    /// <summary>True when the root carries a keyword a name of its own cannot restate.</summary>
    private static bool Narrows(JsonElement shape) =>
        shape.ValueKind == JsonValueKind.Object &&
        shape.EnumerateObject().Any(static keyword => Narrowing.Contains(keyword.Name));

    /// <summary>The distinct text values an enum root declares, in the order the document writes them.</summary>
    public static IReadOnlyList<string> Values(JsonElement shape)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return shape.ValueKind != JsonValueKind.Object ||
            !shape.TryGetProperty("enum", out var values) ||
            values.ValueKind != JsonValueKind.Array
                ? []
                : values.EnumerateArray()
                    .Where(static value => value.ValueKind == JsonValueKind.String)
                    .Select(static value => value.GetString()!)
                    .Where(seen.Add)
                    .ToList();
    }

    /// <summary>True when every value the root allows is a text, so an enum carries them all.</summary>
    private static bool IsTextEnum(JsonElement shape) =>
        shape.TryGetProperty("enum", out var values) &&
        values.ValueKind == JsonValueKind.Array &&
        values.GetArrayLength() > 0 &&
        values.EnumerateArray().All(static value => value.ValueKind == JsonValueKind.String);
}

/// <summary>The named type a component root that writes no class is carried by.</summary>
internal enum ScalarRootKind
{
    /// <summary>A record holding the value the document writes, read and written as that value.</summary>
    Value,

    /// <summary>The values the document lists, as the members of a C# enum named after the root.</summary>
    Enumeration,
}