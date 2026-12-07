namespace OpenApiDotNetCodeGen;

/// <summary>
/// One receiver a scaffolded tree registers: the interface a webhook's delivery is read by and the
/// name the document writes for the webhook, so the registration that mentions the interface can
/// also say which delivery it serves.
/// </summary>
/// <param name="Webhook">The key the document writes in the root <c>webhooks</c> map.</param>
/// <param name="Interface">The interface the host implements to read the delivery.</param>
/// <param name="Payload">The type the interface's method takes, as the receiver names it.</param>
/// <param name="ContentTypes">
/// The media types the webhook declares for its body, so a delivery in any other representation is
/// refused rather than read as JSON it does not claim to be.
/// </param>
internal sealed record WebhookReceiver(
    string Webhook,
    string Interface,
    string Payload,
    IReadOnlyList<string> ContentTypes)
{
    /// <summary>
    /// The type parameter a registration introduces for this receiver, named after the interface's
    /// own stem: <c>INewIssueReceiver</c> registers as <c>TNewIssue</c>.
    /// </summary>
    public string Parameter => "T" + Interface[1..^WebhookReceivers.Suffix.Length];

    /// <summary>
    /// The type the delivery is deserialized as, which is <see cref="Payload"/> for a body the
    /// document types and the list form for a sequence: the receiver reads a sequence as
    /// <c>IReadOnlyList&lt;T&gt;</c>, while the serializer metadata the tree carries names
    /// <c>List&lt;T&gt;</c>, and the list is what that interface accepts.
    /// </summary>
    public string PayloadType => Payload.StartsWith("IReadOnlyList<", StringComparison.Ordinal)
        ? "List<" + Payload["IReadOnlyList<".Length..]
        : Payload;
}