namespace YouTrack.DotNet.Generator;

internal sealed class SchemaInfo
{
    public required string Name { get; init; }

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