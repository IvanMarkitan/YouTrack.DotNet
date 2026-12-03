namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits the route templates of one vertical slice: a nested <c>ApiEndpoints</c> class per
/// resource group, stored in that group's slice folder.
/// </summary>
internal sealed class ApiEndpointsEmitter
{
    private readonly Spec _spec;
    private readonly string _directory;
    private readonly CodeGenSettings _settings;

    public ApiEndpointsEmitter(Spec spec, string directory, CodeGenSettings? settings = null)
    {
        _spec = spec;
        _directory = directory;
        _settings = settings ?? CodeGenSettings.Default;
    }

    public void Emit()
    {
        var groups = _spec.Operations
            .GroupBy(EndpointNaming.Group)
            .OrderBy(static group => group.Key, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            WriteSlice(group.Key, group.ToList());
        }
    }

    private void WriteSlice(string group, List<OperationInfo> operations)
    {
        var writer = new CodeWriter();
        writer.Open("public static partial class ApiEndpoints");

        var baseSegment = EndpointNaming.BaseSegment(operations[0]);
        writer.Line(baseSegment.Length == 0
            ? "/// <summary>Routes that do not start with a resource segment.</summary>"
            : $"/// <summary>Routes under <c>/{Naming.Xml(baseSegment)}</c>.</summary>");
        writer.Open($"public static class {group}");
        writer.Line(baseSegment.Length == 0
            ? "/// <summary>Empty prefix; the routes below are absolute.</summary>"
            : $"/// <summary>Prefix shared by every route under <c>/{Naming.Xml(baseSegment)}</c>.</summary>");
        writer.Line($"public const string Base = \"{Naming.Literal(baseSegment)}\";");

        foreach (var (path, name) in EndpointNaming.ForGroup(operations, group))
        {
            if (name == "Base")
            {
                continue;
            }

            var template = EndpointNaming.Route(path);
            var remainder = EndpointNaming.Remainder(template, baseSegment);
            var value = remainder is null
                ? $"\"{Naming.Literal(template)}\""
                : $"Base + \"{Naming.Literal(remainder)}\"";
            writer.Line($"/// <summary>Route template <c>{Naming.Xml(template)}</c>.</summary>");
            writer.Line($"public const string {name} = {value};");
        }

        writer.Close();
        writer.Close();
        GeneratedFile.Write(
            writer,
            Path.Combine(_directory, group, _settings.FileName($"{group}Endpoints")),
            _settings.Namespace);
    }
}