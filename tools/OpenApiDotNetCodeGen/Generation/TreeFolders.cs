namespace OpenApiDotNetCodeGen;

/// <summary>
/// The folders a run's tree carries by name. Each is a decision about the shape a caller reads, so
/// it is declared once here rather than spelled again at every path that is built: <c>Features</c>
/// groups the client per tag beside the shared transport, <c>Models</c> holds the contracts, and
/// <c>Shared</c> holds what no one tag owns.
/// </summary>
internal static class TreeFolders
{
    /// <summary>The contracts folder with one model per subfolder beneath it.</summary>
    public const string Models = "Models";

    /// <summary>The folder that groups a client's methods by the tag they belong to.</summary>
    public const string Features = "Features";

    /// <summary>The folder for what no tag owns: the transport, the JSON context and the client's siblings.</summary>
    public const string Shared = "Shared";

    /// <summary>The folder the scaffolded API project keeps its envelope and error types in.</summary>
    public const string Transport = "Transport";
}