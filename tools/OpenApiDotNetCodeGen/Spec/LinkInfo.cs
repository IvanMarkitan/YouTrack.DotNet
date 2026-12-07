namespace OpenApiDotNetCodeGen;

/// <summary>
/// One link a selected response declares: the operation a caller can follow from the response and
/// the arguments that follow-up call supplies. The loader follows a link's <c>$ref</c> into
/// <c>components.links</c> before reading it, so a shared link is read the way an inline one is.
/// </summary>
internal sealed record LinkInfo
{
    /// <summary>The key the document writes in the response's <c>links</c> map.</summary>
    public required string Name { get; init; }

    /// <summary>The <c>operationId</c> the link names, or <see langword="null"/> when it writes none.</summary>
    public string? OperationId { get; init; }

    /// <summary>
    /// The <c>operationRef</c> the link names, or <see langword="null"/> when it writes none. It is a
    /// URI reference into another document as often as into this one, so resolving it is the
    /// emitter's work rather than the reader's.
    /// </summary>
    public string? OperationRef { get; init; }

    /// <summary>The parameters the link supplies, in document order.</summary>
    public IReadOnlyList<LinkParameterInfo> Parameters { get; init; } = [];

    /// <summary>
    /// The expression or value the link supplies as the target's request body, or
    /// <see langword="null"/> when it supplies none.
    /// </summary>
    public string? RequestBody { get; init; }

    /// <summary>The document's own prose for the link, or <see langword="null"/> when it writes none.</summary>
    public string? Description { get; init; }

    public bool Equals(LinkInfo? other) =>
        other is not null &&
        Name == other.Name &&
        OperationId == other.OperationId &&
        OperationRef == other.OperationRef &&
        RequestBody == other.RequestBody &&
        Description == other.Description &&
        NodeEquality.SameSequence(Parameters, other.Parameters);

    public override int GetHashCode() =>
        NodeEquality.Combine(
            Name.GetHashCode(),
            NodeEquality.Combine(
                OperationId?.GetHashCode() ?? 0,
                NodeEquality.HashSequence(Parameters)));
}