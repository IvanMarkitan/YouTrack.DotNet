using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// The names, the base URL and the model-domain policy one document is generated with. A generator
/// has no command line, so a consumer hands them over as MSBuild properties — <c>&lt;OpenApiNamespace&gt;</c>
/// and its siblings, which the package's props file forwards to the compilation — or as metadata on
/// the document's <c>AdditionalFiles</c> item, which wins when both name a value.
/// </summary>
/// <param name="Namespace">The client and endpoint namespace; null keeps the document's own.</param>
/// <param name="ContractsNamespace">The model namespace; null keeps the document's own.</param>
/// <param name="ClientName">The client class; null keeps the document's own.</param>
/// <param name="BaseUrl">The base URL a document without <c>servers[0].url</c> runs with.</param>
/// <param name="ModelDomains">The model-folder policy or rule file; null keeps the default.</param>
internal sealed record GeneratorSettings(
    string? Namespace,
    string? ContractsNamespace,
    string? ClientName,
    string? BaseUrl,
    string? ModelDomains)
{
    /// <summary>Nothing set, so every value stays the one the document derives.</summary>
    public static GeneratorSettings None { get; } = new(null, null, null, null, null);

    /// <summary>
    /// The settings <paramref name="file"/> carries: its own metadata first, then the build's
    /// properties, then nothing. An empty value counts as not set, so a blank property leaves the
    /// document's derivation in place rather than naming an empty namespace.
    /// </summary>
    public static GeneratorSettings Read(AnalyzerConfigOptionsProvider provider, AdditionalText file) =>
        new(
            Value(provider, file, "OpenApiNamespace"),
            Value(provider, file, "OpenApiContractsNamespace"),
            Value(provider, file, "OpenApiClientName"),
            Value(provider, file, "OpenApiBaseUrl"),
            Value(provider, file, "OpenApiModelDomains"));

    private static string? Value(
        AnalyzerConfigOptionsProvider provider,
        AdditionalText file,
        string name) =>
        provider.GetOptions(file).TryGetValue(Metadata(name), out var metadata) && metadata.Length > 0
            ? metadata
            : provider.GlobalOptions.TryGetValue(Property(name), out var property) && property.Length > 0
                ? property
                : null;

    /// <summary>The key the compiler files an additional file's metadata under.</summary>
    public static string Metadata(string name) => "build_metadata.AdditionalFiles." + name;

    /// <summary>The key the compiler files a build property under.</summary>
    public static string Property(string name) => "build_property." + name;
}