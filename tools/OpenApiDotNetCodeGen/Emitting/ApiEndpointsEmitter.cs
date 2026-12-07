namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits the route templates of one vertical slice: a nested <c>ApiEndpoints</c> class per
/// resource group, stored in that group's slice folder.
/// </summary>
internal sealed class ApiEndpointsEmitter
{
    private readonly DocumentPlan _source;
    private readonly string _directory;
    private readonly CodeGenSettings _settings;

    public ApiEndpointsEmitter(DocumentPlan source, string directory, CodeGenSettings? settings = null)
    {
        _source = source;
        _directory = directory;
        _settings = settings ?? CodeGenSettings.Default;
    }

    public IReadOnlyList<GeneratedSource> Emit() =>
        _source.Operations
            .GroupBy(operation => EndpointNaming.Group(operation, _source.Tags))
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(group => RenderSlice(group.Key, group.ToList()))
            .ToList();

    private GeneratedSource RenderSlice(string group, List<OperationInfo> operations)
    {
        var name = EndpointNaming.TypeName(group);
        var prefix = EndpointNaming.Prefix(operations[0]);
        var writer = CodeWriter.Empty.WithBlock(
            "public static partial class ApiEndpoints",
            outer => outer
                .WithLine(prefix.Length == 0
                    ? "/// <summary>Routes that do not start with a resource segment.</summary>"
                    : $"/// <summary>Routes under <c>/{Naming.Xml(prefix)}</c>.</summary>")
                .WithBlock($"public static class {name}", inner =>
                {
                    inner = inner
                        .WithLine(prefix.Length == 0
                            ? "/// <summary>Empty prefix; the routes below are absolute.</summary>"
                            : $"/// <summary>Prefix shared by every route under <c>/{Naming.Xml(prefix)}</c>.</summary>")
                        .WithLine($"public const string Base = \"{Naming.Literal(prefix)}\";");

                    foreach (var (path, name) in EndpointNaming.ForGroup(operations, group))
                    {
                        if (name == "Base")
                        {
                            continue;
                        }

                        var template = EndpointNaming.Route(path);
                        var remainder = EndpointNaming.Remainder(template, prefix);
                        var value = remainder is null
                            ? $"\"{Naming.Literal(template)}\""
                            : $"Base + \"{Naming.Literal(remainder)}\"";
                        inner = inner
                            .WithLine($"/// <summary>Route template <c>{Naming.Xml(template)}</c>.</summary>")
                            .WithLine($"public const string {name} = {value};");
                    }

                    return inner;
                }));

        return GeneratedFile.Render(
            writer,
            Path.Combine(
                EndpointNaming.Folder(_directory, group),
                _settings.FileName($"{name}Endpoints")),
            _settings.Namespace);
    }
}
