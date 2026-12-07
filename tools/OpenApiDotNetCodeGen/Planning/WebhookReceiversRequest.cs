namespace OpenApiDotNetCodeGen;

/// <summary>
/// The webhooks a document declares, ready to emit: the plan the payload types are read from, the
/// folder the receivers land in, and the settings that decide the file name and namespace.
/// </summary>
internal sealed record WebhookReceiversRequest(
    DocumentPlan Source,
    string Directory,
    CodeGenSettings Settings);