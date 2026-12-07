namespace OpenApiDotNetCodeGen;

/// <summary>
/// One entry of the document's root <c>tags</c> array: the name an operation's <c>tags</c> reaches
/// it by, and the tag it is nested under. The hierarchy decides the feature group, so a child tag's
/// operations are grouped beneath its parent's.
/// </summary>
internal sealed record TagInfo
{
    /// <summary>The name an operation writes in its own <c>tags</c> array.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The name of the tag this one is nested under, or <see langword="null"/> for a root tag. A
    /// parent the document does not declare still names a level: the chain stops there.
    /// </summary>
    public string? Parent { get; init; }

    /// <summary>
    /// The <c>externalDocs.url</c> the tag writes, or null when it writes none. An operation that
    /// carries the tag and writes no <c>externalDocs</c> of its own reads it, so the prose a tag
    /// names reaches every member of its group.
    /// </summary>
    public string? ExternalDocs { get; init; }

    public bool Equals(TagInfo? other) =>
        other is not null &&
        Name == other.Name &&
        Parent == other.Parent &&
        ExternalDocs == other.ExternalDocs;

    public override int GetHashCode() =>
        NodeEquality.Combine(Name.GetHashCode(), Parent?.GetHashCode() ?? 0);
}