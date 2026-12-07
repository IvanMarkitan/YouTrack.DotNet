namespace OpenApiDotNetCodeGen;

/// <summary>
/// One webhook the document declares: the name it is known by and the operation the server sends
/// when it fires. A webhook carries no URL — the caller registers one with the provider — so the
/// operation's path is the name the document writes, and its request body is the payload the
/// server delivers.
/// </summary>
internal sealed record WebhookInfo
{
    /// <summary>The key the document writes in the root <c>webhooks</c> map.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The operation the server sends when the webhook fires, with the parameters, body and
    /// responses the document declares for it. Its path is the webhook's name, since the document
    /// names no route.
    /// </summary>
    public required OperationInfo Operation { get; init; }

    public bool Equals(WebhookInfo? other) =>
        other is not null &&
        Name == other.Name &&
        Operation.Equals(other.Operation);

    public override int GetHashCode() =>
        NodeEquality.Combine(Name.GetHashCode(), Operation.GetHashCode());
}