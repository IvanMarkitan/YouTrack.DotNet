namespace OpenApiDotNetCodeGen;

/// <summary>
/// The inputs one scaffold pass reads: the settings the document decided, the options the caller
/// supplied, the folders the tree sits in, the base URL the runtime answers with, the names the
/// files carry and whether the document names a <c>mutualTLS</c> scheme, whose certificate only the
/// registration can hold. Grouping them keeps a pass's signature one argument wide, so a caller
/// names the field it fills rather than counting positions.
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
    bool ClientCertificate = false);