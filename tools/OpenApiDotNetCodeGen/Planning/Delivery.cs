namespace OpenApiDotNetCodeGen;

/// <summary>
/// One delivery a scaffolded tree registers and dispatches: the interface a host implements to read
/// it, the payload that interface's method takes, and the media types the document declares for the
/// body. A webhook is known by the key the root <c>webhooks</c> map writes, and a callback by the
/// verb and route the server delivers to, so a delivery carries whichever of the two the document
/// declared.
/// </summary>
internal sealed record Delivery
{
    /// <summary>The suffix every receiver interface takes after the name it is read by.</summary>
    internal const string Suffix = "Receiver";

    /// <summary>The interface the host implements to read the delivery.</summary>
    public required string Interface { get; init; }

    /// <summary>The type the interface's method takes, as the receiver names it.</summary>
    public required string Payload { get; init; }

    /// <summary>
    /// The media types the document declares for the body, so a delivery in any other representation
    /// is refused rather than read as JSON it does not claim to be.
    /// </summary>
    public IReadOnlyList<string> ContentTypes { get; init; } = [];

    /// <summary>The webhook's key, or <see langword="null"/> when the delivery is a callback.</summary>
    public string? Webhook { get; init; }

    /// <summary>The verb of the callback's operation, or <see langword="null"/> for a webhook.</summary>
    public string? Verb { get; init; }

    /// <summary>The route the callback declares, or <see langword="null"/> for a webhook.</summary>
    public string? Route { get; init; }

    /// <summary>
    /// The type parameter a registration introduces for this delivery, named after the interface's
    /// own stem: <c>INewIssueReceiver</c> registers as <c>TNewIssue</c>.
    /// </summary>
    public string Parameter => "T" + Interface[1..^Suffix.Length];

    /// <summary>
    /// What the delivery is, in the words a type parameter's documentation uses: the webhook's name,
    /// or the verb and route the server delivers a callback to.
    /// </summary>
    public string Description => Webhook is { } webhook
        ? $"the <c>{Naming.Xml(webhook)}</c> webhook"
        : $"the <c>{Naming.Xml(Verb!.ToUpperInvariant() + " " + Route!)}</c> callback";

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