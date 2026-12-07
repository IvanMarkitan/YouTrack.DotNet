namespace OpenApiDotNetCodeGen;

/// <summary>
/// What a run decides before it writes anything: who it is, which policy chose the folders, where the
/// rule file goes, the base URL a document without a server falls back to, and the folders it stages
/// before swapping them in. Nothing here touches the disk, so planning a run has no effect.
/// </summary>
internal sealed record GenerationPlan(
    SpecNames Identity,
    ModelDomainPolicy Domains,
    string? RuleFile,
    string FallbackBaseUrl,
    GenerationLayout Layout);

/// <summary>
/// The absolute paths one run uses: the targets it swaps in, the staging trees it fills first, and the
/// project folders a scaffold writes.
/// </summary>
internal sealed record GenerationLayout(
    string SdkDirectory,
    string ContractsDirectory,
    string? ApiDirectory,
    string? ConsumerDirectory,
    string? SolutionName,
    string ModelsDirectory,
    string FeaturesDirectory,
    string? EndpointsDirectory,
    string ModelsStaging,
    string FeaturesStaging,
    string? EndpointsStaging,
    string? JsonSchemaDirectory,
    string? JsonSchemaStaging)
{
    /// <summary>
    /// Where the interfaces, endpoint constants and shared surface go: the Api project in a split
    /// run, the SDK tree otherwise.
    /// </summary>
    internal string SurfaceStaging => EndpointsStaging ?? FeaturesStaging;
}