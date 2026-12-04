using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal sealed class SchemaInfo
{
    public required string Name { get; init; }

    /// <summary>True when the schema declares a union at its root, which no class of its own can carry.</summary>
    public bool IsUnion { get; init; }

    /// <summary>
    /// True when the emitter writes no class for the schema: a union that nothing derives from, so
    /// <c>JsonElement</c> is the only representation left unless its members are the subtypes of
    /// one discriminated base, which <see cref="Spec.UnionBase"/> then names. A union some schema
    /// derives from is the polymorphic base of a hierarchy and keeps its class.
    /// </summary>
    public bool MapsToJsonElement { get; set; }

    /// <summary>
    /// True when the root declares no member a class can hold — a scalar, an array, a map, or a
    /// boolean schema, which admits every value or none — so no class is written and a reference
    /// is typed from <see cref="Shape"/> instead.
    /// </summary>
    public bool IsScalarRoot { get; init; }

    /// <summary>True when the schema itself is read-only rather than one of its properties.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>True when the schema itself is write-only rather than one of its properties.</summary>
    public bool WriteOnly { get; init; }

    /// <summary>True when the schema itself is marked <c>deprecated</c>, so its class is obsolete.</summary>
    public bool Deprecated { get; init; }

    /// <summary>The schema object as written, kept so a reference to it can be typed and remarked.</summary>
    public JsonElement Shape { get; init; }

    public string? Description { get; init; }

    /// <summary>
    /// The <c>ByName</c> key of the base, settled once every model is registered: a base written
    /// as a pointer into a <c>$defs</c> container names the model that member became, which is not
    /// the pointer's tail.
    /// </summary>
    public string? BaseName { get; set; }

    /// <summary>The reference the base type came from, kept so a non-schema target can be reported.</summary>
    public string? BaseReference { get; init; }

    /// <summary>Further <c>allOf</c> bases, whose properties are copied in for single inheritance.</summary>
    public List<string> ExtraBaseReferences { get; init; } = [];

    public List<PropertyInfo> Properties { get; init; } = [];

    public HashSet<string> Required { get; init; } = new(StringComparer.Ordinal);

    public string? DiscriminatorProperty { get; init; }

    public Dictionary<string, string> DiscriminatorMapping { get; init; } = new(StringComparer.Ordinal);

    public List<string> Children { get; } = [];
}