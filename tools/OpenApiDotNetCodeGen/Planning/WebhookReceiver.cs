namespace OpenApiDotNetCodeGen;

/// <summary>
/// One receiver a scaffolded tree registers: the interface a webhook's delivery is read by and the
/// name the document writes for the webhook, so the registration that mentions the interface can
/// also say which delivery it serves.
/// </summary>
/// <param name="Webhook">The key the document writes in the root <c>webhooks</c> map.</param>
/// <param name="Interface">The interface the host implements to read the delivery.</param>
internal sealed record WebhookReceiver(string Webhook, string Interface)
{
    /// <summary>
    /// The type parameter a registration introduces for this receiver, named after the interface's
    /// own stem: <c>INewIssueReceiver</c> registers as <c>TNewIssue</c>.
    /// </summary>
    public string Parameter => "T" + Interface[1..^WebhookReceivers.Suffix.Length];
}