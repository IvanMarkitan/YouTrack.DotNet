namespace OpenApiDotNetCodeGen;

/// <summary>
/// The inputs one scaffold pass reads: the settings the document decided, the options the caller
/// supplied, the folders the tree sits in, the base URL the runtime answers with, the SPDX licence,
/// the contact and the documentation URL the document states, the names the files carry, the
/// security plan the run built and the receivers its webhooks wrote. The plan is what lets the
/// registration hold a <c>mutualTLS</c> certificate and the tree state an OAuth flow's own details,
/// and the receivers are what the registration a host implements is written from. Grouping them
/// keeps a pass's signature one argument wide, so a caller names the field it fills rather than
/// counting positions.
/// </summary>
internal sealed record ScaffoldRequest(
    CodeGenSettings Settings,
    GenerationOptions Options,
    string SdkDirectory,
    string? ApiDirectory,
    string ContractsDirectory,
    string? ConsumerDirectory,
    string BaseUrl,
    string? License = null,
    SpecContact? Contact = null,
    string? ExternalDocs = null,
    string? SolutionName = null,
    bool RenderOnly = false,
    SecurityPlan? Security = null,
    IReadOnlyList<Delivery>? Receivers = null);