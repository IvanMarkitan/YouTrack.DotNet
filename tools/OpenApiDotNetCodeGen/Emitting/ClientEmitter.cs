namespace OpenApiDotNetCodeGen;

/// <summary>Emits the operations of one vertical slice as a partial client class.</summary>
internal sealed class ClientEmitter
{
    private readonly DocumentPlan _source;
    private readonly SchemaTyper _typer;
    private readonly string _directory;
    private readonly IReadOnlyDictionary<OperationInfo, string> _names;
    private readonly CodeGenSettings _settings;
    private readonly SecurityPlan? _security;
    private readonly IReadOnlyDictionary<ParameterInfo, string> _defaults;
    private readonly SortedSet<string> _serialized = new(StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<OperationInfo, IReadOnlyList<LinkFollowUp?>> _followUps;
    private readonly Dictionary<OperationInfo, (OperationPlan Plan, string Endpoint, string Group)>
        _operationPlans = [];

    public ClientEmitter(
        DocumentPlan source,
        string directory,
        IReadOnlyDictionary<OperationInfo, string> names,
        CodeGenSettings? settings = null,
        SecurityPlan? security = null)
    {
        _source = source;
        _typer = new SchemaTyper(source);
        _directory = directory;
        _names = names;
        _settings = settings ?? CodeGenSettings.Default;
        _security = security;
        _defaults = source.Defaults.Names;
        _followUps = LinkFollowUps.All(source, names);
    }

    public IReadOnlyList<GeneratedSource> Emit()
    {
        // Every group is planned before the first file is rendered, because a follow-up call is
        // emitted beside the response that links to it while sending an operation another group owns.
        var planned = _source.Operations
            .GroupBy(operation => EndpointNaming.Group(operation, _source.Tags))
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(group => (Group: group.Key, Operations: Plans(group.Key, group)))
            .ToList();
        var groups = planned
            .Select(item => RenderFile(item.Group, item.Operations))
            .ToList();
        return RenderCredentialDeclarations() is { } credentials
            ? [.. groups, credentials]
            : groups;
    }

    /// <summary>
    /// The C# types the emitted operations hand to the serializer, collected as their plans are
    /// built. The serializer context the tree carries registers each of them.
    /// </summary>
    public IReadOnlyList<string> SerializedTypes => _serialized.ToList();

    private List<(OperationPlan Plan, string Endpoint)> Plans(
        string group,
        IEnumerable<OperationInfo> operations)
    {
        var endpoints = EndpointNaming.ForGroup(operations, group)
            .ToDictionary(static item => item.Path, static item => item.Name, StringComparer.Ordinal);
        var plans = operations
            .Select(operation => (
                Plan: OperationPlan.Create(new(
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
                        : null)),
                Endpoint: endpoints[EndpointNaming.Route(operation.Path)]))
            .ToList();
        foreach (var (plan, endpoint) in plans)
        {
            _operationPlans[plan.Operation] = (plan, endpoint, group);
            _serialized.UnionWith(plan.SerializedTypes());
        }

        return plans;
    }

    /// <summary>
    /// Declares the settable credential of every scheme the operations name — of every alternative,
    /// since a request can be sent under any one — and the index that chooses the alternative when
    /// the alternatives send different schemes. The file is rendered only when one exists, so a
    /// document whose security is one bearer token under one alternative — or declares none — emits
    /// nothing here.
    /// </summary>
    private GeneratedSource? RenderCredentialDeclarations()
    {
        var credentials = _security?.Credentials ?? [];
        if (credentials.Count == 0)
        {
            return null;
        }

        var writer = CodeWriter.Empty.WithBlock(
            $"public sealed partial class {_settings.ClientClassName}",
            body =>
            {
                var first = true;
                foreach (var scheme in credentials)
                {
                    if (!first)
                    {
                        body = body.WithLine();
                    }

                    first = false;
                    var where = scheme.Kind switch
                    {
                        SecurityKind.QueryKey => " as one more query pair",
                        SecurityKind.HeaderKey => " in the request header it names",
                        SecurityKind.CookieKey => " in the request cookie it names",
                        SecurityKind.Basic => " as an Authorization: Basic header",
                        _ => string.Empty,
                    };
                    body = body
                        .WithLine(
                            $"/// <summary>The credential of the <c>{Naming.Xml(scheme.Name)}</c> security scheme " +
                            $"({Naming.Xml(scheme.Description)}), sent{where}.</summary>")
                        .WithLine(
                            "/// <remarks>Set it before calling an operation whose <c>security</c> names the scheme; " +
                            "a null value sends no credential.</remarks>")
                        .WithLine($"public string? {_security!.Property(scheme)} {{ get; set; }}");
                }

                if (_security!.OffersAlternatives)
                {
                    if (!first)
                    {
                        body = body.WithLine();
                    }

                    body = body
                        .WithLine(
                            "/// <summary>Which of an operation's <c>security</c> alternatives its requests " +
                            "carry, by index.</summary>")
                        .WithLine(
                            "/// <remarks>Zero, the default, sends the first alternative. A value past the last " +
                            "alternative an operation offers sends its last.</remarks>")
                        .WithLine("public int SecurityAlternative { get; set; }");
                }

                return body;
            });

        return GeneratedFile.Render(
            writer,
            Path.Combine(_directory, TreeFolders.Shared, _settings.FileName(_settings.ClientClassName + "Security")),
            _settings.Namespace,
            contractsImport: _settings.ContractsImport);
    }

    /// <summary>
    /// The follow-up calls one operation's response links make, in document order. A link naming
    /// another document names no call the run can emit, so it keeps only the constant and the remark
    /// the link class writes for it.
    /// </summary>
    private IEnumerable<LinkFollowUp> FollowUps(OperationInfo operation) =>
        _followUps[operation].OfType<LinkFollowUp>();

    private GeneratedSource RenderFile(
        string group,
        List<(OperationPlan Plan, string Endpoint)> operations)
    {
        var writer = CodeWriter.Empty.WithBlock(
            $"public sealed partial class {_settings.ClientClassName}",
            body =>
            {
                var first = true;
                foreach (var (plan, endpoint) in operations)
                {
                    if (!first)
                    {
                        body = body.WithLine();
                    }

                    first = false;
                    body = WriteOperation(body, group, plan, endpoint);

                    // A response link becomes a call of its own, emitted beside the answer that
                    // declares it and standing for the operation it points at.
                    foreach (var followUp in FollowUps(plan.Operation))
                    {
                        var (target, targetEndpoint, targetGroup) = _operationPlans[followUp.Target];
                        body = body.WithLine();
                        body = WriteOperation(
                            body,
                            targetGroup,
                            target.Linked(followUp, plan.ResponseEnvelopeType),
                            targetEndpoint);
                    }
                }

                return body;
            });

        return GeneratedFile.Render(
            writer,
            Path.Combine(
                EndpointNaming.Folder(_directory, group),
                _settings.FileName($"{EndpointNaming.Leaf(group)}Client")),
            _settings.Namespace,
            operations.Any(item => Deprecation.OperationNamesDeprecatedModel(_source, item.Plan.Operation)),
            _settings.ContractsImport);
    }

    private CodeWriter WriteOperation(CodeWriter writer, string group, OperationPlan plan, string endpointName)
    {
        var selection = new Selection(_security?.Alternatives(plan.Operation) ?? []);
        var queryKeys = selection.OfKind(SecurityKind.QueryKey);
        var cookieKeys = selection.OfKind(SecurityKind.CookieKey);
        var sendsQuery = plan.QueryParameters.Count > 0 || queryKeys.Count > 0;

        writer = plan.WriteInheritedDocumentation(writer, _settings.ApiInterfaceName);

        if (plan.Operation.Deprecated)
        {
            writer = writer.WithLine(Deprecation.Attribute);
        }

        writer = writer.WithLine($"public async {plan.Response.Signature} {plan.MethodName}(");
        writer = writer.WithIndent();
        var signature = plan.ParameterLines();
        for (var index = 0; index < signature.Count; index++)
        {
            writer = writer.WithLine(signature[index] + (index == signature.Count - 1 ? string.Empty : ","));
        }

        writer = writer.WithOutdent();
        writer = writer.WithLine(")");
        writer = writer.WithLine("{");
        writer = writer.WithIndent();

        // A linked call reads the arguments the response already carries into the names the rest of
        // the body uses, so the route, the query and the headers are written the same either way.
        foreach (var local in plan.LinkLocals)
        {
            writer = writer.WithLine(local);
        }

        if (selection.Chooses)
        {
            writer = writer
                .WithLine($"var securityAlternative = Math.Clamp(SecurityAlternative, 0, {selection.Last});")
                .WithLine();
        }

        if (sendsQuery)
        {
            writer = writer.WithLine("List<KeyValuePair<string, string?>> queryParameters = [];");
            foreach (var scheme in queryKeys)
            {
                writer = WriteQueryCredential(writer, scheme, selection);
            }

            foreach (var (parameter, name) in plan.QueryParameters)
            {
                writer = WriteQueryParameter(writer, plan, parameter, name);
            }
        }

        // An operation whose own servers entry names a root sends there instead of the client's,
        // so the route is written as the absolute URL it resolves to.
        var endpoint = plan.Operation.BaseUrl is { } operationBaseUrl
            ? $"\"{Naming.Literal(operationBaseUrl)}\" + ApiEndpoints.{EndpointNaming.TypeName(group)}.{endpointName}"
            : $"ApiEndpoints.{EndpointNaming.TypeName(group)}.{endpointName}";
        var pathArguments = plan.PathParameters
            .Select(item => PathArgument(item.Parameter, item.Name, plan))
            .ToList();
        var pathExpression = pathArguments.Count == 0
            ? endpoint
            : $"BuildPath({endpoint}, {string.Join(", ", pathArguments)})";

        var queryArgument = sendsQuery ? "queryParameters" : "null";
        var reservedNames = plan.QueryParameters
            .Where(static item => item.Parameter.AllowReserved)
            .Select(static item => $"\"{Naming.Literal(item.Parameter.Name)}\"")
            .ToList();
        var urlExpression = plan.QueryString is { } query
            ? $"BuildUri({pathExpression}, {queryArgument}, {RawQueryExpression(query)})"
            : reservedNames.Count > 0
                ? $"BuildUriReserved({pathExpression}, queryParameters, {string.Join(", ", reservedNames)})"
                : $"BuildUri({pathExpression}, {queryArgument})";
        writer = writer.WithLine($"var url = {urlExpression};");
        writer = writer.WithLine($"using var request = new HttpRequestMessage({HttpMethodExpression(plan.Operation.Verb)}, url);");

        writer = WriteHeaders(writer, plan);
        writer = WriteCookies(writer, plan, selection);
        writer = WriteCredentialLines(writer, selection);

        if (plan.Operation.Body is { } body)
        {
            writer = body.Kind == BodyKind.Multipart
                ? MultipartBodyWriter.Write(writer, plan)
                : WriteBody(writer, plan, body);
        }

        // The message is built by now, so the caller's hook sees the URL, headers, cookie and body
        // it can amend.
        writer = writer.WithLine($"{plan.ConfigureRequest}?.Invoke(request);");

        // Every operation answers an envelope, so the body, its status code and its headers reach
        // the caller together whether or not the document declares a header.
        switch (plan.Response.Kind)
        {
            case ResponseKind.Void:
                writer = writer.WithLine($"return await SendEnvelopeAsync(request, {plan.Response.Completion}, {plan.CancellationToken}).ConfigureAwait(false);");
                break;
            case ResponseKind.Text:
                writer = writer.WithLine($"return await SendTextEnvelopeAsync(request, {plan.Response.Completion}, {plan.CancellationToken}).ConfigureAwait(false);");
                break;
            case ResponseKind.Binary:
                writer = writer.WithLine(
                    plan.Response.Element == "Stream"
                        ? $"return await SendStreamEnvelopeAsync(request, {plan.Response.Completion}, {plan.CancellationToken}).ConfigureAwait(false);"
                        : $"return await SendBytesEnvelopeAsync(request, {plan.Response.Completion}, {plan.CancellationToken}).ConfigureAwait(false);");
                break;
            case ResponseKind.Single when plan.Response.Element == "JsonElement":
                writer = writer.WithLine($"return await SendEnvelopeAsync<JsonElement>(request, {plan.Response.Completion}, {plan.CancellationToken}).ConfigureAwait(false);");
                break;
            case ResponseKind.Single:
                writer = writer.WithLine($"return await SendRequiredEnvelopeAsync<{plan.Response.Element}>(request, {plan.Response.Completion}, {plan.CancellationToken}).ConfigureAwait(false);");
                break;
            default:
                writer = writer.WithLine($"return await SendArrayEnvelopeAsync<{plan.Response.Element}>(request, {plan.Response.Completion}, {plan.CancellationToken}).ConfigureAwait(false);");
                break;
        }

        writer = writer.WithOutdent();
        writer = writer.WithLine("}");
        return writer;
    }

    /// <summary>
    /// Writes the message's content from the body argument — JSON, a form, a stream or a string.
    /// A required body is checked and written as content; an optional one is written only when
    /// the caller supplied it, so leaving it out sends no content at all.
    /// </summary>
    private static CodeWriter WriteBody(CodeWriter writer, OperationPlan plan, BodyInfo body)
    {
        if (body.Required)
        {
            writer = writer.WithLine($"ArgumentNullException.ThrowIfNull({plan.BodyName});");
        }
        else
        {
            writer = writer.WithLine($"if ({plan.BodyName} is not null)");
            writer = writer.WithLine("{");
            writer = writer.WithIndent();
        }

        var value = plan.BodyValue;
        switch (body.Kind)
        {
            case BodyKind.Json:
                var json = MediaTypes.Wire(body.ContentType);
                writer = writer.WithLine(json == "application/json"
                    ? $"request.Content = JsonBody({value});"
                    : $"request.Content = JsonBody({value}, \"{Naming.Literal(json)}\");");
                break;
            case BodyKind.Form:
                writer = writer.WithLine(plan.FormFields.Count == 0
                    ? $"request.Content = FormBody({value});"
                    : $"request.Content = FormBody({value}, {FormFieldList(plan.FormFields)});");
                break;
            case BodyKind.Binary:
                writer = writer.WithLine(plan.ReportsProgress
                    ? $"request.Content = Progress(new StreamContent({value}), {plan.Progress});"
                    : $"request.Content = new StreamContent({value});");
                writer = writer.WithLine(
                    $"request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(\"{Naming.Literal(MediaTypes.Wire(body.ContentType))}\");");
                break;
            default:
                writer = writer.WithLine(
                    $"request.Content = new StringContent({value}, Encoding.UTF8, \"{Naming.Literal(MediaTypes.Wire(body.ContentType))}\");");
                break;
        }

        if (!body.Required)
        {
            writer = writer.WithOutdent();
            writer = writer.WithLine("}");
        }

        return writer;
    }

    /// <summary>
    /// The descriptors a form body passes beside its value: one per encoding entry, carrying only
    /// the keywords the document wrote, since the runtime already assumes the rest.
    /// </summary>
    private static string FormFieldList(IReadOnlyList<FormField> fields) =>
        string.Join(
            ", ",
            fields.Select(field =>
            {
                var initializer = new List<string>();
                if (field.Style != "form")
                {
                    initializer.Add($"Style = \"{Naming.Literal(field.Style)}\"");
                }

                if (field.Explode is { } explode)
                {
                    initializer.Add(explode ? "Explode = true" : "Explode = false");
                }

                if (field.AllowReserved)
                {
                    initializer.Add("AllowReserved = true");
                }

                var expression = $"new FormField(\"{Naming.Literal(field.Name)}\")";
                return initializer.Count == 0
                    ? expression
                    : expression + " { " + string.Join(", ", initializer) + " }";
            }));

    private static CodeWriter WriteQueryParameter(CodeWriter writer, OperationPlan plan, ParameterInfo parameter, string name)
    {
        var queryName = Naming.Literal(parameter.Name);
        var entry = plan.EntryVariable(parameter.Name);
        var guard = Guard(parameter, name);
        switch (QueryTyping.KindOf(parameter))
        {
            case QueryKind.String:
                writer = writer.WithLine($"{guard}queryParameters.Add(new(\"{queryName}\", {name}));");
                if (SendsEmptyValue(parameter))
                {
                    writer = writer.WithLine(
                        $"if ({name} is null) queryParameters.Add(new(\"{queryName}\", string.Empty));");
                }

                break;
            case QueryKind.DeepObject:
                writer = writer.WithLine(
                    $"{guard}foreach (var entry in {name}) " +
                    $"queryParameters.Add(new(\"{queryName}[\" + entry.Key + \"]\", entry.Value));");
                break;
            case QueryKind.Boolean:
                writer = writer.WithLine(
                    $"{guard}queryParameters.Add(new(\"{queryName}\", " +
                    $"{(NonNullable(parameter) ? $"{name} ? \"true\" : \"false\"" : $"{name}.Value ? \"true\" : \"false\"")}));");
                break;
            case QueryKind.Integer:
            case QueryKind.Long:
                writer = writer.WithLine(
                    $"{guard}queryParameters.Add(new(\"{queryName}\", " +
                    $"{(NonNullable(parameter) ? $"{name}.ToString(CultureInfo.InvariantCulture)" : $"{name}.Value.ToString(CultureInfo.InvariantCulture)")}));");
                break;
            case QueryKind.Json:
                writer = writer.WithLine($"{guard}queryParameters.Add(new(\"{queryName}\", JsonQueryString({name})));");
                break;
            case QueryKind.StringArray:
            case QueryKind.BooleanArray:
            case QueryKind.IntegerArray:
            case QueryKind.LongArray:
                if (!parameter.Explode && parameter.Style is "form" or "spaceDelimited" or "pipeDelimited")
                {
                    var separator = parameter.Style switch
                    {
                        "spaceDelimited" => " ",
                        "pipeDelimited" => "|",
                        _ => ",",
                    };
                    writer = writer.WithLine(
                        $"{guard}queryParameters.Add(new(\"{queryName}\", " +
                        $"{ArrayValue(parameter, name, entry, separator)}));");
                }
                else
                {
                    writer = writer.WithLine($"{guard}foreach (var {entry} in {name}) queryParameters.Add(new(\"{queryName}\", {ElementValue(parameter, entry)}));");
                }

                break;
        }

        return writer;
    }

    /// <summary>
    /// Adds a query API key as one more pair, before the operation's own parameters, so a credential
    /// the document requires is sent the way an apiKey in the query is defined to be.
    /// </summary>
    private CodeWriter WriteQueryCredential(CodeWriter writer, SecurityScheme scheme, Selection selection)
    {
        var property = _security!.Property(scheme);
        return writer.WithLine(
            $"if ({selection.Guard(scheme)}{property} is not null) queryParameters.Add(new(" +
            $"\"{Naming.Literal(scheme.ParameterName!)}\", {property}));");
    }

    /// <summary>
    /// Sends a header or cookie API key, and the colon-joined user and password of a Basic scheme,
    /// from the property the caller set. A bearer token is not written here: the scaffolded client's
    /// token constructor owns that header.
    /// </summary>
    private CodeWriter WriteCredentialLines(CodeWriter writer, Selection selection)
    {
        foreach (var scheme in selection.Schemes)
        {
            var property = _security!.Property(scheme);
            var guard = selection.Guard(scheme);
            switch (scheme.Kind)
            {
                case SecurityKind.HeaderKey:
                    writer = writer.WithLine(
                        $"if ({guard}{property} is not null) request.Headers.TryAddWithoutValidation(" +
                        $"\"{Naming.Literal(scheme.ParameterName!)}\", {property});");
                    break;
                case SecurityKind.Basic:
                    writer = writer.WithLine(
                        $"if ({guard}{property} is not null) request.Headers.TryAddWithoutValidation(" +
                        $"\"Authorization\", \"Basic \" + Convert.ToBase64String(Encoding.UTF8.GetBytes({property})));");
                    break;
            }
        }

        return writer;
    }

    private static CodeWriter WriteHeaders(CodeWriter writer, OperationPlan plan)
    {
        foreach (var (parameter, name) in plan.HeaderParameters)
        {
            writer = writer.WithLine(
                $"{Guard(parameter, name)}request.Headers.TryAddWithoutValidation(" +
                $"\"{Naming.Literal(parameter.Name)}\", {HeaderValue(parameter, name, plan.EntryVariable(parameter.Name))});");
        }

        return writer;
    }

    private CodeWriter WriteCookies(
        CodeWriter writer,
        OperationPlan plan,
        Selection selection)
    {
        var cookieKeys = selection.OfKind(SecurityKind.CookieKey);
        if (plan.CookieParameters.Count == 0 && cookieKeys.Count == 0)
        {
            return writer;
        }

        writer = writer.WithLine("List<string> cookies = [];");
        foreach (var scheme in cookieKeys)
        {
            var property = _security!.Property(scheme);
            var name = Naming.Literal(scheme.ParameterName + "=");
            writer = writer.WithLine(
                $"if ({selection.Guard(scheme)}{property} is not null) cookies.Add(\"{name}\" + {property});");
        }

        foreach (var (parameter, name) in plan.CookieParameters)
        {
            var cookieName = Naming.Literal(parameter.Name);
            var entry = plan.EntryVariable(parameter.Name);
            var kind = QueryTyping.KindOf(parameter.Schema);
            if (parameter.Explode && kind is QueryKind.StringArray
                or QueryKind.BooleanArray
                or QueryKind.IntegerArray
                or QueryKind.LongArray)
            {
                writer = writer.WithLine(
                    $"{Guard(parameter, name)}foreach (var {entry} in {name}) " +
                    $"cookies.Add(\"{cookieName}=\" + {ElementValue(parameter, entry)});");
            }
            else
            {
                writer = writer.WithLine(
                    $"{Guard(parameter, name)}cookies.Add(\"{cookieName}=\" + " +
                    $"{HeaderValue(parameter, name, entry)});");
            }
        }

        return writer.WithLine("if (cookies.Count > 0) request.Headers.TryAddWithoutValidation(\"Cookie\", string.Join(\"; \", cookies));");
    }

    /// <summary>
    /// A required parameter is unguarded only when its schema forbids null; a document that allows
    /// null keeps the nullable type even though the argument has no default, so the value is sent
    /// only when it is not null.
    /// </summary>
    private static bool NonNullable(ParameterInfo parameter) =>
        parameter.Required && !parameter.Nullable;

    private static string Guard(ParameterInfo parameter, string name) =>
        NonNullable(parameter) && QueryTyping.KindOf(parameter.Schema) is
            QueryKind.Boolean
            or QueryKind.Integer
            or QueryKind.Long
            or QueryKind.Json
            ? string.Empty
            : $"if ({name} is not null) ";

    /// <summary>
    /// True when leaving the value out would drop a pair the document asked to keep: a query
    /// parameter declared <c>allowEmptyValue</c> whose C# value may be null sends <c>?name=</c>
    /// instead of no pair at all. A required parameter the document's schema forbids null carries
    /// a value whenever the method is called, so it needs no second line.
    /// </summary>
    private static bool SendsEmptyValue(ParameterInfo parameter) =>
        parameter.AllowEmptyValue && !NonNullable(parameter);

    private static string HeaderValue(ParameterInfo parameter, string name, string entry) =>
        QueryTyping.KindOf(parameter) switch
        {
            QueryKind.String => NonNullable(parameter) ? name : $"{name}!",
            QueryKind.Boolean =>
                NonNullable(parameter)
                    ? $"({name} ? \"true\" : \"false\")"
                    : $"({name}.Value ? \"true\" : \"false\")",
            QueryKind.Integer or QueryKind.Long =>
                NonNullable(parameter)
                    ? $"{name}.ToString(CultureInfo.InvariantCulture)"
                    : $"{name}.Value.ToString(CultureInfo.InvariantCulture)",
            QueryKind.Json => $"JsonQueryString({name})",
            QueryKind.HeaderObject when parameter.Explode =>
                $"string.Join(\",\", {name}.Select(static {entry} => {entry}.Key + \"=\" + {entry}.Value))",
            QueryKind.HeaderObject =>
                $"string.Join(\",\", {name}.SelectMany(static {entry} => new[] " +
                $"{{ {entry}.Key, {entry}.Value ?? string.Empty }}))",
            _ => ArrayValue(parameter, name, entry, ","),
        };

    private static string ElementValue(ParameterInfo parameter, string name) =>
        QueryTyping.KindOf(parameter.Schema) switch
        {
            QueryKind.String or QueryKind.StringArray => name,
            QueryKind.Boolean or QueryKind.BooleanArray =>
                $"({name} ? \"true\" : \"false\")",
            QueryKind.Integer or QueryKind.Long
                or QueryKind.IntegerArray or QueryKind.LongArray =>
                $"{name}.ToString(CultureInfo.InvariantCulture)",
            _ => name,
        };

    private static string ArrayValue(ParameterInfo parameter, string name, string entry, string separator) =>
        QueryTyping.KindOf(parameter.Schema) switch
        {
            QueryKind.StringArray => $"string.Join(\"{Naming.Literal(separator)}\", {name})",
            QueryKind.BooleanArray =>
                $"string.Join(\"{Naming.Literal(separator)}\", {name}.Select(static {entry} => {entry} ? \"true\" : \"false\"))",
            _ => $"string.Join(\"{Naming.Literal(separator)}\", {name}.Select(static {entry} => {entry}.ToString(CultureInfo.InvariantCulture)))",
        };

    /// <summary>
    /// The C# expression one path parameter contributes to the route: every value escaped on its
    /// own, in the form the parameter's style names. <c>simple</c> writes the value bare,
    /// <c>label</c> prefixes a dot, and <c>matrix</c> writes <c>name=</c> after a semicolon; a list
    /// is one part per value when exploded and comma-joined when not, except that a <c>label</c>
    /// list joins on a dot either way.
    /// </summary>
    private static string PathArgument(ParameterInfo parameter, string name, OperationPlan plan)
    {
        var matrix = Naming.Literal(";" + parameter.Name + "=");
        var text = PathText(parameter, name);
        var kind = QueryTyping.KindOf(parameter);
        if (kind is not (QueryKind.StringArray or QueryKind.BooleanArray
            or QueryKind.IntegerArray or QueryKind.LongArray))
        {
            return parameter.Style switch
            {
                "label" => $"\"{Naming.Literal(".")}\" + {text}",
                "matrix" => $"\"{matrix}\" + {text}",
                _ => text,
            };
        }

        var entry = plan.EntryVariable(parameter.Name);
        var item = $"Uri.EscapeDataString({ElementValue(parameter, entry)})";
        var selector = $"{name}.Select(static {entry} => {item})";
        switch (parameter.Style)
        {
            case "label":
                return $"\"{Naming.Literal(".")}\" + " +
                    $"string.Join(\"{Naming.Literal(parameter.Explode ? "." : ",")}\", {selector})";
            case "matrix" when parameter.Explode:
                return $"string.Join(\";\", {name}.Select(static {entry} => \"{matrix}\" + {item}))";
            case "matrix":
                return $"\"{matrix}\" + string.Join(\",\", {selector})";
            default:
                return $"string.Join(\",\", {selector})";
        }
    }

    private static string PathText(ParameterInfo parameter, string name) =>
        QueryTyping.KindOf(parameter) switch
        {
            QueryKind.Boolean => $"({name} ? \"true\" : \"false\")",
            QueryKind.Integer or QueryKind.Long => $"{name}.ToString(CultureInfo.InvariantCulture)",
            QueryKind.Json => $"Uri.EscapeDataString(JsonQueryString({name}))",
            _ => $"Uri.EscapeDataString({name})",
        };

    private static string RawQueryExpression(
        (ParameterInfo Parameter, string Name, string Type) query) =>
        query.Type == "string?"
            ? query.Name
            : query.Parameter.ContentType is { } contentType &&
                MediaTypes.KindOf(contentType) == BodyKind.Form
                ? $"FormQueryString({query.Name})"
                : $"JsonQueryString({query.Name})";

    private static string HttpMethodExpression(string verb) => verb switch
    {
        "get" => "HttpMethod.Get",
        "post" => "HttpMethod.Post",
        "put" => "HttpMethod.Put",
        "patch" => "HttpMethod.Patch",
        "delete" => "HttpMethod.Delete",
        "options" => "HttpMethod.Options",
        "head" => "HttpMethod.Head",
        "trace" => "HttpMethod.Trace",
        "query" => "new HttpMethod(\"QUERY\")",
        _ => $"new HttpMethod(\"{Naming.Literal(verb)}\")",
    };

    /// <summary>
    /// The alternatives one operation's <c>security</c> offers, read once per emitted method: the
    /// schemes any of them carries, and the guard that sends a scheme only under the alternatives
    /// naming it.
    /// </summary>
    private sealed record Selection(IReadOnlyList<IReadOnlyList<SecurityScheme>> Alternatives)
    {
        /// <summary>The schemes any alternative carries, once each, in the order they appear.</summary>
        public IReadOnlyList<SecurityScheme> Schemes { get; } = Carried(Alternatives);

        /// <summary>Each scheme's guard, keyed by the name the document gives the scheme.</summary>
        public IReadOnlyDictionary<string, string> Guards { get; } =
            Carried(Alternatives).ToDictionary(
                static scheme => scheme.Name,
                scheme => GuardFor(Alternatives, scheme),
                StringComparer.Ordinal);

        /// <summary>
        /// Whether a request reads the client's index at all: some alternative sends a scheme
        /// another omits.
        /// </summary>
        public bool Chooses => Guards.Values.Any(static guard => guard.Length > 0);

        /// <summary>The last alternative's index, the one the client's own value is clamped to.</summary>
        public int Last => Alternatives.Count - 1;

        /// <summary>The schemes of one kind that any alternative carries.</summary>
        public IReadOnlyList<SecurityScheme> OfKind(SecurityKind kind) =>
            Schemes.Where(scheme => scheme.Kind == kind).ToList();

        public string Guard(SecurityScheme scheme) => Guards[scheme.Name];

        private static IReadOnlyList<SecurityScheme> Carried(
            IReadOnlyList<IReadOnlyList<SecurityScheme>> alternatives) =>
            alternatives
                .SelectMany(static alternative => alternative)
                .DistinctBy(static scheme => scheme.Name, StringComparer.Ordinal)
                .ToList();

        /// <summary>
        /// The prefix an <c>if</c> sends a scheme under: empty when every alternative names it, so
        /// the guard stays the null check; otherwise the client's index tested against the
        /// alternatives that do name it.
        /// </summary>
        private static string GuardFor(
            IReadOnlyList<IReadOnlyList<SecurityScheme>> alternatives,
            SecurityScheme scheme)
        {
            if (alternatives.Count < 2)
            {
                return string.Empty;
            }

            var indices = alternatives
                .Select((alternative, index) => (Alternative: alternative, Index: index))
                .Where(candidate => candidate.Alternative.Any(
                    carried => string.Equals(carried.Name, scheme.Name, StringComparison.Ordinal)))
                .Select(static candidate => candidate.Index)
                .ToList();

            return indices.Count == alternatives.Count
                ? string.Empty
                : $"securityAlternative is {string.Join(" or ", indices)} && ";
        }
    }
}
