namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits one vertical slice's contribution to the API interface, the typed surface
/// the client class implements.
/// </summary>
internal sealed class InterfaceEmitter
{
    private readonly Spec _spec;
    private readonly SchemaTyper _typer;
    private readonly string _directory;
    private readonly IReadOnlyDictionary<OperationInfo, string> _names;
    private readonly CodeGenSettings _settings;
    private readonly IReadOnlyDictionary<ParameterInfo, string> _defaults;

    public InterfaceEmitter(
        Spec spec,
        string directory,
        IReadOnlyDictionary<OperationInfo, string> names,
        CodeGenSettings? settings = null)
    {
        _spec = spec;
        _typer = new SchemaTyper(spec);
        _directory = directory;
        _names = names;
        _settings = settings ?? CodeGenSettings.Default;
        _defaults = ParameterDefaults.For(spec.Operations).Names;
    }

    public IReadOnlyList<GeneratedSource> Emit() =>
        _spec.Operations
            .GroupBy(EndpointNaming.Group)
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(group => RenderSlice(group.Key, group.ToList()))
            .ToList();

    private GeneratedSource RenderSlice(string group, List<OperationInfo> operations)
    {
        var writer = CodeWriter.Empty.WithBlock(
            $"public partial interface {_settings.ApiInterfaceName}",
            body =>
            {
                var first = true;
                foreach (var operation in operations)
                {
                    if (!first)
                    {
                        body = body.WithLine();
                    }

                    first = false;
                    body = WriteOperation(body, OperationPlan.Create(
                        operation,
                        _names[operation],
                        _spec.TypeNameOf,
                        _spec.UnionTypeName,
                        _typer,
                        _settings,
                        _defaults,
                        ParameterGroup.Applies(operation)
                            ? ParameterGroup.TypeName(_names[operation], _spec)
                            : null));
                }

                return body;
            });

        return GeneratedFile.Render(
            writer,
            Path.Combine(_directory, group, _settings.FileName($"{group}Api")),
            _settings.Namespace,
            operations.Any(operation => Deprecation.OperationNamesDeprecatedModel(_spec, operation)),
            _settings.ContractsImport);
    }

    private static CodeWriter WriteOperation(CodeWriter writer, OperationPlan plan)
    {
        writer = plan.WriteDocumentation(writer);
        if (plan.Operation.Deprecated)
        {
            writer = writer.WithLine(Deprecation.Attribute);
        }

        writer = writer.WithLine($"{plan.Response.Signature} {plan.MethodName}(");
        writer = writer.WithIndent();
        var signature = plan.ParameterLines();
        for (var index = 0; index < signature.Count; index++)
        {
            writer = writer.WithLine(signature[index] + (index == signature.Count - 1 ? string.Empty : ","));
        }

        writer = writer.WithOutdent();
        writer = writer.WithLine(");");
        return writer;
    }
}