namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits the documented declarations of the two partial surface types, one file each. Every
/// vertical slice extends them, so the public types keep a single declaration while each slice
/// owns its members.
/// </summary>
internal sealed class ApiSurfaceEmitter
{
    private readonly string _directory;
    private readonly CodeGenSettings _settings;
    private readonly bool _namesClient;

    /// <param name="namesClient">
    /// False in a split run: the interface is emitted into the Api assembly while the client class
    /// lives in the Sdk one, so a <c>cref</c> to it would not resolve and the build would warn.
    /// </param>
    public ApiSurfaceEmitter(string directory, CodeGenSettings? settings = null, bool namesClient = true)
    {
        _directory = directory;
        _settings = settings ?? CodeGenSettings.Default;
        _namesClient = namesClient;
    }

    public IReadOnlyList<GeneratedSource> Emit() => [RenderEndpoints(), RenderInterface()];

    private GeneratedSource RenderEndpoints()
    {
        var endpoints = CodeWriter.Empty
            .WithLine("/// <summary>Route templates for every operation, grouped by resource.</summary>")
            .WithLine("public static partial class ApiEndpoints")
            .WithLine("{")
            .WithLine("}");
        return GeneratedFile.Render(
            endpoints,
            Path.Combine(_directory, TreeFolders.Shared, _settings.FileName("ApiEndpoints")),
            _settings.Namespace);
    }

    private GeneratedSource RenderInterface()
    {
        var surface = CodeWriter.Empty
            .WithLine(
                _namesClient
                    ? $"/// <summary>The typed {Naming.Xml(_settings.ServiceName)} REST operations implemented by " +
                      $"<see cref=\"{_settings.ClientClassName}\"/>.</summary>"
                    : $"/// <summary>The typed {Naming.Xml(_settings.ServiceName)} REST operations the " +
                      $"client implements.</summary>")
            .WithLine($"public partial interface {_settings.ApiInterfaceName}")
            .WithLine("{")
            .WithLine("}");
        return GeneratedFile.Render(
            surface,
            Path.Combine(_directory, TreeFolders.Shared, _settings.FileName(_settings.ApiInterfaceName)),
            _settings.Namespace);
    }
}