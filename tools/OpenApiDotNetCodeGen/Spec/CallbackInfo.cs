namespace OpenApiDotNetCodeGen;

/// <summary>
/// One callback an operation declares: the runtime expression the server delivers it to and the
/// operation it sends when it does. The callback's own request body is the payload the server
/// delivers, so the model registered for it is the type a caller reads the delivery as.
/// </summary>
internal sealed record CallbackInfo
{
    /// <summary>The key the document writes in the operation's <c>callbacks</c> map.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The runtime expression the document writes as the callback's path, such as
    /// <c>{$request.body#/url}</c>: the route the server delivers the payload to.
    /// </summary>
    public required string Expression { get; init; }

    /// <summary>
    /// The operation the server sends to <see cref="Expression"/>. Its path is the expression
    /// itself, so the method name and the model names read from the callback rather than a document
    /// path.
    /// </summary>
    public required OperationInfo Operation { get; init; }

    public bool Equals(CallbackInfo? other) =>
        other is not null &&
        Name == other.Name &&
        Expression == other.Expression &&
        Operation.Equals(other.Operation);

    public override int GetHashCode() =>
        NodeEquality.Combine(Name.GetHashCode(), Expression.GetHashCode());
}