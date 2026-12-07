namespace OpenApiDotNetCodeGen;

/// <summary>
/// Emits one vertical slice's contribution to the API interface, the typed surface
/// the client class implements. A response link becomes a member here too, beside the operation that
/// declares it, so a caller holding the interface can take the follow-up call the client emits.
/// </summary>
internal sealed class InterfaceEmitter
{
    private readonly DocumentPlan _source;
    private readonly SchemaTyper _typer;
    private readonly string _directory;
    private readonly IReadOnlyDictionary<OperationInfo, string> _names;
    private readonly CodeGenSettings _settings;
    private readonly IReadOnlyDictionary<ParameterInfo, string> _defaults;
    private readonly IReadOnlyDictionary<OperationInfo, IReadOnlyList<LinkFollowUp?>> _followUps;

    public InterfaceEmitter(
        DocumentPlan source,
        string directory,
        IReadOnlyDictionary<OperationInfo, string> names,
        CodeGenSettings? settings = null)
    {
        _source = source;
        _typer = new SchemaTyper(source);
        _directory = directory;
        _names = names;
        _settings = settings ?? CodeGenSettings.Default;
        _defaults = source.Defaults.Names;
        _followUps = LinkFollowUps.All(source, names);
    }

    public IReadOnlyList<GeneratedSource> Emit() =>
        _source.Operations
            .GroupBy(operation => EndpointNaming.Group(operation, _source.Tags))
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
                    var source = Plan(operation);
                    body = WriteOperation(body, source);

                    // The follow-up stands beside the answer that links to it, the way the client
                    // emits it, and takes the target operation's own signature with the arguments
                    // the response already carries left out.
                    foreach (var followUp in _followUps[operation].OfType<LinkFollowUp>())
                    {
                        body = body.WithLine();
                        body = WriteOperation(body, Plan(followUp.Target).Linked(followUp, source.ResponseEnvelopeType));
                    }
                }

                return body;
            });

        return GeneratedFile.Render(
            writer,
            Path.Combine(
                EndpointNaming.Folder(_directory, group),
                _settings.FileName($"{EndpointNaming.Leaf(group)}Api")),
            _settings.Namespace,
            operations.Any(operation => Deprecation.OperationNamesDeprecatedModel(_source, operation)),
            _settings.ContractsImport);
    }

    /// <summary>The plan one operation's interface member is written from.</summary>
    private OperationPlan Plan(OperationInfo operation) =>
        OperationPlan.Create(new(
            Operation: operation,
            MethodName: _names[operation],
            TypeName: _source.TypeNameOf,
            UnionType: _source.UnionTypeName,
            Typer: _typer,
            Settings: _settings,
            DefaultNames: _defaults,
            ParametersType: ParameterGroup.Applies(operation)
                ? ParameterGroup.TypeName(_names[operation], _source)
                : null,
            ResponseHeadersType: ResponseHeaders.Applies(operation)
                ? ResponseHeaders.TypeName(_names[operation], _source)
                : null));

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