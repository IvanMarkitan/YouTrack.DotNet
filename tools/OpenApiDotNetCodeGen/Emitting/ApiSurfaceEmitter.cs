namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits the documented declarations of the two partial surface types. Every vertical slice
/// extends them, so the public types keep a single declaration while each slice owns its members.
/// </summary>
internal sealed class ApiSurfaceEmitter
{
    private readonly string _directory;
    private readonly CodeGenSettings _settings;

    public ApiSurfaceEmitter(string directory, CodeGenSettings? settings = null)
    {
        _directory = directory;
        _settings = settings ?? CodeGenSettings.Default;
    }

    public void Emit()
    {
        var writer = new CodeWriter();
        writer.Line("/// <summary>Route templates for every operation, grouped by resource.</summary>");
        writer.Line("public static partial class ApiEndpoints");
        writer.Line("{");
        writer.Line("}");
        writer.Line();
        writer.Line(
            $"/// <summary>The typed {Naming.Xml(_settings.ServiceName)} REST operations implemented by " +
            $"<see cref=\"{_settings.ClientClassName}\"/>.</summary>");
        writer.Line($"public partial interface {_settings.ApiInterfaceName}");
        writer.Line("{");
        writer.Line("}");
        GeneratedFile.Write(
            writer,
            Path.Combine(_directory, "Shared", _settings.FileName("ApiSurface")),
            _settings.Namespace);
    }
}