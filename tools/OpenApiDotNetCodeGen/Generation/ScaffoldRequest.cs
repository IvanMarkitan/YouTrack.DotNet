namespace OpenApiDotNetCodeGen;

/// <summary>
/// The inputs one scaffold pass reads: the settings the document decided, the options the caller
/// supplied, the folders the tree sits in, the base URL the runtime answers with, the names the
/// files carry and the security plan the run built. The plan is what lets the registration hold a
/// <c>mutualTLS</c> certificate and the tree state an OAuth flow's own details. Grouping them keeps
/// a pass's signature one argument wide, so a caller names the field it fills rather than counting
/// positions.
/// </summary>
internal sealed record ScaffoldRequest(
    CodeGenSettings Settings,
    GenerationOptions Options,
    string SdkDirectory,
    string? ApiDirectory,
    string ContractsDirectory,
    string? ConsumerDirectory,
    string BaseUrl,
    string? SolutionName = null,
    bool RenderOnly = false,
    SecurityPlan? Security = null);