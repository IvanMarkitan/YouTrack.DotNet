using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// What a component root becomes: the one class it owns, or the reason it owns none. The case is
/// derived from the schema's own shape and the subtypes that name it as a base, so nothing has to be
/// filled in after the schema is read and no caller can observe a half-settled classification.
/// </summary>
internal abstract record SchemaRoot
{
    private SchemaRoot()
    {
    }

    /// <summary>The root writes a class, so every reference to it names that class.</summary>
    public sealed record Class : SchemaRoot;

    /// <summary>
    /// A class of its own, but not one the document's members describe: an array whose
    /// <c>prefixItems</c> types each position, written as a positional record so a caller reads the
    /// value by name rather than by index.
    /// </summary>
    public sealed record Tuple : SchemaRoot;

    /// <summary>
    /// No class: the root declares a scalar, an array, a map, a boolean or an enum, so a reference is
    /// carried by a type named after the root (see <see cref="ScalarRoots"/>) rather than by the
    /// shape, unless the document narrows the value with a keyword the name cannot restate.
    /// </summary>
    public sealed record Scalar : SchemaRoot;

    /// <summary>
    /// No class: a union nothing derives from, so a reference is raw JSON unless its members are
    /// the subtypes of one discriminated base, which <see cref="DocumentPlan.UnionBase"/> then names.
    /// </summary>
    public sealed record Union : SchemaRoot;
}

internal sealed record SchemaInfo
{
    /// <summary>
    /// The name the schema is registered by: the component key, or the name the loader synthesized
    /// for an inline model. Every reference and every base is written in it, so it stays the wire's
    /// name however the class it names is spelled.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// The <c>title</c> the schema writes, when it writes one: the document's own name for what the
    /// schema types, which the generated type is written under. It is kept beside the registered
    /// name rather than in its place, because a reference names the registered one.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// The C# name the schema's model is written under, settled when the load registers it: the
    /// title repaired the way any other name is when the schema writes one, and the registered name
    /// otherwise, numbered when another model already holds it. Every stage reads this field rather
    /// than repairing a name of its own, so the class that is declared and the member that is typed
    /// cannot disagree.
    /// </summary>
    public string TypeName { get; init; } = string.Empty;

    /// <summary>True when the schema declares a union at its root, which no class of its own can carry.</summary>
    public bool IsUnion { get; init; }

    /// <summary>
    /// What this root becomes. A union that some subtype names as its base is the polymorphic base
    /// of a hierarchy and keeps its class; one nothing derives from has no class of its own, so it
    /// is typed as raw JSON unless its members share a discriminated base.
    /// </summary>
    public SchemaRoot Root =>
        IsUnion && Children.Count == 0 ? new SchemaRoot.Union()
        : IsTuple ? new SchemaRoot.Tuple()
        : IsScalarRoot ? new SchemaRoot.Scalar()
        : new SchemaRoot.Class();

    /// <summary>
    /// True when the root writes a class of its own — the members the document declares, or the
    /// positions a <c>prefixItems</c> list types — so a reference to it names that class.
    /// </summary>
    public bool WritesClass => Root is SchemaRoot.Class or SchemaRoot.Tuple;

    /// <summary>
    /// True when the root arrays its values by position: a <c>prefixItems</c> list types each one, so
    /// the root is written as a positional record rather than as an array of one element type.
    /// </summary>
    public bool IsTuple { get; init; }

    /// <summary>
    /// The model registered for each <c>prefixItems</c> entry, in order, or the empty string for one
    /// no class holds. <see cref="SchemaInfo.Shape"/> keeps the schemas themselves.
    /// </summary>
    public IReadOnlyList<string> TupleItems { get; init; } = [];

    /// <summary>
    /// The model the <c>items</c> tail of a tuple is typed as, or the empty string when its elements
    /// name no class: the tail is read as raw JSON, a list or a scalar.
    /// </summary>
    public string TupleTail { get; init; } = string.Empty;

    /// <summary>
    /// True when the root declares no member a class can hold — a scalar, an array, a map, or a
    /// boolean schema, which admits every value or none — so no class is written and a reference is
    /// carried by the type named after the root, or by <see cref="Shape"/> when the document narrows
    /// the value with a keyword that name cannot restate.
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
    public string? BaseName { get; init; }

    /// <summary>The reference the base type came from, kept so a non-schema target can be reported.</summary>
    public string? BaseReference { get; init; }

    /// <summary>Further <c>allOf</c> bases, whose properties are copied in for single inheritance.</summary>
    public IReadOnlyList<string> ExtraBaseReferences { get; init; } = [];

    public IReadOnlyList<PropertyInfo> Properties { get; init; } = [];

    /// <summary>The property names the document requires, in the order it writes them.</summary>
    public IReadOnlyCollection<string> Required { get; init; } = [];

    public string? DiscriminatorProperty { get; init; }

    public IReadOnlyDictionary<string, string> DiscriminatorMapping { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public IReadOnlyList<string> Children { get; init; } = [];

    public bool Equals(SchemaInfo? other) =>
        other is not null &&
        Name == other.Name &&
        TypeName == other.TypeName &&
        IsUnion == other.IsUnion &&
        IsScalarRoot == other.IsScalarRoot &&
        IsTuple == other.IsTuple &&
        ReadOnly == other.ReadOnly &&
        WriteOnly == other.WriteOnly &&
        Deprecated == other.Deprecated &&
        Description == other.Description &&
        BaseName == other.BaseName &&
        BaseReference == other.BaseReference &&
        DiscriminatorProperty == other.DiscriminatorProperty &&
        NodeEquality.SameSchema(Shape, other.Shape) &&
        NodeEquality.SameSequence(ExtraBaseReferences, other.ExtraBaseReferences) &&
        NodeEquality.SameSequence(TupleItems, other.TupleItems) &&
        TupleTail == other.TupleTail &&
        NodeEquality.SameSequence(Properties, other.Properties) &&
        NodeEquality.SameSequence(Children, other.Children) &&
        NodeEquality.SameSet(Required, other.Required) &&
        NodeEquality.SameMap(DiscriminatorMapping, other.DiscriminatorMapping);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            Name.GetHashCode(),
            NodeEquality.Combine(
                TypeName.GetHashCode(),
                NodeEquality.Combine(
                    NodeEquality.HashSchema(Shape),
                    NodeEquality.HashSequence(Properties))));
}