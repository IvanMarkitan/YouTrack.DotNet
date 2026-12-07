namespace OpenApiDotNetCodeGen;

/// <summary>
/// One parameter a response link supplies: the name the target operation declares and the runtime
/// expression or literal the link hands it. Both are kept as the document writes them, because the
/// value is read from the response at call time and the generator cannot compute it.
/// </summary>
internal sealed record LinkParameterInfo
{
    /// <summary>The parameter's name, which is the one the target operation declares.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The runtime expression, such as <c>$response.body#/id</c>, or the literal value, rendered as
    /// the text a constant can carry.
    /// </summary>
    public required string Value { get; init; }

    public bool Equals(LinkParameterInfo? other) =>
        other is not null &&
        Name == other.Name &&
        Value == other.Value;

    public override int GetHashCode() =>
        NodeEquality.Combine(Name.GetHashCode(), Value.GetHashCode());
}