namespace OpenApiDotNetCodeGen;

internal sealed class SchemaInfo
{
    public required string Name { get; init; }

    /// <summary>True when the schema declares a union at its root, which no class can carry.</summary>
    public bool IsUnion { get; init; }

    /// <summary>
    /// True when the emitter writes no class for the schema: a union that nothing derives from, so
    /// <c>JsonElement</c> is the only representation left and every <c>$ref</c> to it maps there.
    /// A union some schema derives from is the polymorphic base of a hierarchy and keeps its class.
    /// </summary>
    public bool MapsToJsonElement { get; set; }

    public string? Description { get; init; }

    public string? BaseName { get; init; }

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