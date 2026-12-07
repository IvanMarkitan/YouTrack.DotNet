namespace OpenApiDotNetCodeGen;

/// <summary>
/// The plain values a <c>netstandard2.0</c> caller hands to an emit-only run: the document's path
/// and text, the root its folders sit under, and whatever the caller decided for the names, the base
/// URL and the model folders. It carries constructor arguments rather than the options type because
/// an <c>init</c> setter this assembly states cannot be called from such a caller — the polyfilled
/// <c>IsExternalInit</c> it sees is a different type from the framework's — and one record keeps the
/// entry point one argument wide while every field stays named at the call site.
/// </summary>
/// <param name="Path">The document's path, which names the folder its files are told they came from.</param>
/// <param name="Text">The document itself, already read.</param>
/// <param name="RootDirectory">The folder the run's folders sit under.</param>
/// <param name="ClientNamespace">The namespace the client is written in, or <see langword="null"/> for the derived one.</param>
/// <param name="ContractsNamespace">The namespace the contracts are written in, or <see langword="null"/> for the derived one.</param>
/// <param name="ClientName">The client class's name, or <see langword="null"/> for the derived one.</param>
/// <param name="BaseUrl">The base URL the runtime falls back to, or <see langword="null"/> for the document's own.</param>
/// <param name="ModelDomains">One model-domain rule as written in a rule file, or <see langword="null"/> for folder-per-tag.</param>
public sealed record TextGenerationRequest(
    string Path,
    string Text,
    string RootDirectory,
    string? ClientNamespace = null,
    string? ContractsNamespace = null,
    string? ClientName = null,
    string? BaseUrl = null,
    string? ModelDomains = null);