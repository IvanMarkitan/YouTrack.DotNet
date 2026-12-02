namespace OpenApiDotNetCodeGen;

/// <summary>Everything a generation run needs; the library reads and writes only these paths.</summary>
public sealed record GenerationOptions
{
    /// <summary>The marker the generated files carry by default: <c>IssuesClient.g.cs</c>.</summary>
    public const string DefaultFileSuffix = ".g.cs";

    public required string SpecPath { get; init; }

    public required string SdkDirectory { get; init; }

    /// <summary>Defaults to a folder named after <see cref="ContractsNamespace"/> beside the SDK.</summary>
    public string? ContractsDirectory { get; init; }

    /// <summary>Check the document against the official OpenAPI JSON Schema before linting.</summary>
    public bool ValidateAgainstOfficialSchema { get; init; }

    /// <summary>The namespace of the emitted client and endpoint types.</summary>
    public string Namespace { get; init; } = "YouTrack.DotNet";

    /// <summary>The namespace of the emitted models; defaults to <c>&lt;Namespace&gt;.Contracts</c>.</summary>
    public string? ContractsNamespace { get; init; }

    public string ClientClassName { get; init; } = "YouTrackClient";

    public string ApiInterfaceName { get; init; } = "IYouTrackApi";

    public string DiscriminatorAttributeName { get; init; } = "YouTrackDiscriminator";

    /// <summary>The product name used in generated documentation text.</summary>
    public string ServiceName { get; init; } = "YouTrack";

    /// <summary>Used when the document carries no absolute <c>servers[0].url</c>.</summary>
    public string FallbackBaseUrl { get; init; } = Spec.FallbackBaseUrl;

    /// <summary>The model folder used when no rule recognizes a schema name.</summary>
    public string FallbackModelDomain { get; init; } = "Shared";

    /// <summary>Maps a schema name to its model folder; defaults to the YouTrack domain rules.</summary>
    public Func<string, string>? ModelDomainSelector { get; init; }

    /// <summary>
    /// Appended to every generated file stem. The default marks the files as generated; an empty
    /// value writes plain <c>.cs</c> names.
    /// </summary>
    public string FileSuffix { get; init; } = DefaultFileSuffix;
}