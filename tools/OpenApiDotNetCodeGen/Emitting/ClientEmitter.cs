namespace OpenApiDotNetCodeGen;

/// <summary>Emits the operations of one vertical slice as a partial client class.</summary>
internal sealed class ClientEmitter
{
    private readonly Spec _spec;
    private readonly SchemaTyper _typer;
    private readonly string _directory;
    private readonly IReadOnlyDictionary<OperationInfo, string> _names;
    private readonly CodeGenSettings _settings;
    private readonly SecurityPlan? _security;
    private readonly IReadOnlyDictionary<ParameterInfo, string> _defaults;

    public ClientEmitter(
        Spec spec,
        string directory,
        IReadOnlyDictionary<OperationInfo, string> names,
        CodeGenSettings? settings = null,
        SecurityPlan? security = null)
    {
        _spec = spec;
        _typer = new SchemaTyper(spec);
        _directory = directory;
        _names = names;
        _settings = settings ?? CodeGenSettings.Default;
        _security = security;
        _defaults = ParameterDefaults.For(spec.Operations).Names;
    }

    public void Emit()
    {
        var groups = _spec.Operations
            .GroupBy(EndpointNaming.Group)
            .OrderBy(static group => group.Key, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var endpoints = EndpointNaming.ForGroup(group, group.Key)
                .ToDictionary(static item => item.Path, static item => item.Name, StringComparer.Ordinal);
            var plans = group
                .Select(operation => (
                    Plan: OperationPlan.Create(
                        operation,
                        _names[operation],
                        _spec.TypeNameOf,
                        _spec.UnionTypeName,
                        _typer,
                        _settings,
                        _defaults,
                        ParameterGroup.Applies(operation)
                            ? ParameterGroup.TypeName(_names[operation], _spec)
                            : null),
                    Endpoint: endpoints[EndpointNaming.Route(operation.Path)]))
                .ToList();
            WriteFile(group.Key, plans);
        }

        WriteCredentialDeclarations();
    }

    /// <summary>
    /// Declares the settable credential of every scheme the operations name and the client's token
    /// constructor does not carry. The file is written only when one exists, so a document whose
    /// security is one bearer token — or declares none — emits nothing here.
    /// </summary>
    private void WriteCredentialDeclarations()
    {
        var credentials = _security?.Credentials ?? [];
        if (credentials.Count == 0)
        {
            return;
        }

        var writer = new CodeWriter();
        writer.Open($"public sealed partial class {_settings.ClientClassName}");

        var first = true;
        foreach (var scheme in credentials)
        {
            if (!first)
            {
                writer.Line();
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
            writer.Line(
                $"/// <summary>The credential of the <c>{Naming.Xml(scheme.Name)}</c> security scheme " +
                $"({Naming.Xml(scheme.Description)}), sent{where}.</summary>");
            writer.Line(
                "/// <remarks>Set it before calling an operation whose <c>security</c> names the scheme; " +
                "a null value sends no credential.</remarks>");
            writer.Line($"public string? {_security!.Property(scheme)} {{ get; set; }}");
        }

        writer.Close();
        GeneratedFile.Write(
            writer,
            Path.Combine(_directory, "Shared", _settings.FileName(_settings.ClientClassName + "Security")),
            _settings.Namespace,
            contractsImport: _settings.ContractsImport);
    }

    private void WriteFile(
        string group,
        List<(OperationPlan Plan, string Endpoint)> operations)
    {
        var writer = new CodeWriter();
        writer.Open($"public sealed partial class {_settings.ClientClassName}");

        var first = true;
        foreach (var (plan, endpoint) in operations)
        {
            if (!first)
            {
                writer.Line();
            }

            first = false;
            WriteOperation(writer, group, plan, endpoint);
        }

        writer.Close();
        GeneratedFile.Write(
            writer,
            Path.Combine(_directory, group, _settings.FileName($"{group}Client")),
            _settings.Namespace,
            operations.Any(item => Deprecation.OperationNamesDeprecatedModel(_spec, item.Plan.Operation)),
            _settings.ContractsImport);
    }

    private void WriteOperation(CodeWriter writer, string group, OperationPlan plan, string endpointName)
    {
        var credentials = _security?.Applied(plan.Operation) ?? [];
        var queryKeys = credentials
            .Where(static scheme => scheme.Kind == SecurityKind.QueryKey)
            .ToList();
        var cookieKeys = credentials
            .Where(static scheme => scheme.Kind == SecurityKind.CookieKey)
            .ToList();
        var sendsQuery = plan.QueryParameters.Count > 0 || queryKeys.Count > 0;

        plan.WriteInheritedDocumentation(writer, _settings.ApiInterfaceName);

        if (plan.Operation.Deprecated)
        {
            writer.Line(Deprecation.Attribute);
        }

        writer.Line($"public async {plan.Response.Signature} {plan.MethodName}(");
        writer.Indent();
        var signature = plan.ParameterLines();
        for (var index = 0; index < signature.Count; index++)
        {
            writer.Line(signature[index] + (index == signature.Count - 1 ? string.Empty : ","));
        }

        writer.Outdent();
        writer.Line(")");
        writer.Line("{");
        writer.Indent();

        if (sendsQuery)
        {
            writer.Line("var queryParameters = new List<KeyValuePair<string, string?>>();");
            foreach (var scheme in queryKeys)
            {
                WriteQueryCredential(writer, scheme);
            }

            foreach (var (parameter, name) in plan.QueryParameters)
            {
                WriteQueryParameter(writer, parameter, name);
            }
        }

        var endpoint = $"ApiEndpoints.{group}.{endpointName}";
        var pathArguments = plan.PathParameters
            .Select(static item => $"Uri.EscapeDataString({item.Name})")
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
        writer.Line($"var url = {urlExpression};");
        writer.Line($"using var request = new HttpRequestMessage({HttpMethodExpression(plan.Operation.Verb)}, url);");

        WriteHeaders(writer, plan);
        WriteCookies(writer, plan, cookieKeys);
        WriteCredentialLines(writer, credentials);

        if (plan.Operation.Body is { } body)
        {
            switch (body.Kind)
            {
                case BodyKind.Multipart:
                    MultipartBodyWriter.Write(writer, plan);
                    break;
                case BodyKind.Json:
                    writer.Line($"ArgumentNullException.ThrowIfNull({plan.BodyName});");
                    var json = MediaTypes.Wire(body.ContentType);
                    writer.Line(json == "application/json"
                        ? $"request.Content = JsonBody({plan.BodyName});"
                        : $"request.Content = JsonBody({plan.BodyName}, \"{Naming.Literal(json)}\");");
                    break;
                case BodyKind.Form:
                    writer.Line($"ArgumentNullException.ThrowIfNull({plan.BodyName});");
                    writer.Line($"request.Content = FormBody({plan.BodyName});");
                    break;
                case BodyKind.Binary:
                    writer.Line($"ArgumentNullException.ThrowIfNull({plan.BodyName});");
                    writer.Line($"request.Content = new StreamContent({plan.BodyName});");
                    writer.Line(
                        $"request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(\"{Naming.Literal(MediaTypes.Wire(body.ContentType))}\");");
                    break;
                default:
                    writer.Line($"ArgumentNullException.ThrowIfNull({plan.BodyName});");
                    writer.Line(
                        $"request.Content = new StringContent({plan.BodyName}, Encoding.UTF8, \"{Naming.Literal(MediaTypes.Wire(body.ContentType))}\");");
                    break;
            }
        }

        // The message is built by now, so the caller's hook sees the URL, headers, cookie and body
        // it can amend.
        writer.Line($"{plan.ConfigureRequest}?.Invoke(request);");

        if (plan.Response.HasHeaders)
        {
            switch (plan.Response.Kind)
            {
                case ResponseKind.Void:
                    writer.Line($"return await SendEnvelopeAsync(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                case ResponseKind.Text:
                    writer.Line($"return await SendTextEnvelopeAsync(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                case ResponseKind.Binary:
                    writer.Line($"return await SendBytesEnvelopeAsync(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                case ResponseKind.Single:
                    writer.Line($"return await SendEnvelopeAsync<{plan.Response.Element}>(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                default:
                    writer.Line($"return await SendArrayEnvelopeAsync<{plan.Response.Element}>(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
            }
        }
        else
        {
            switch (plan.Response.Kind)
            {
                case ResponseKind.Void:
                    writer.Line($"await SendAsync(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                case ResponseKind.Text:
                    writer.Line($"return await SendTextAsync(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                case ResponseKind.Binary:
                    writer.Line($"return await SendBytesAsync(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                case ResponseKind.Single:
                    writer.Line(plan.Response.Element == "JsonElement"
                        ? $"return await SendAsync<JsonElement>(request, {plan.CancellationToken}).ConfigureAwait(false);"
                        : $"return await SendRequiredAsync<{plan.Response.Element}>(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    break;
                default:
                    writer.Line($"var result = await SendAsync<List<{plan.Response.Element}>>(request, {plan.CancellationToken}).ConfigureAwait(false);");
                    writer.Line("return result ?? [];");
                    break;
            }
        }

        writer.Outdent();
        writer.Line("}");
    }

    private static void WriteQueryParameter(CodeWriter writer, ParameterInfo parameter, string name)
    {
        var queryName = Naming.Literal(parameter.Name);
        var guard = Guard(parameter, name);
        switch (QueryTyping.KindOf(parameter))
        {
            case QueryKind.String:
                writer.Line($"{guard}queryParameters.Add(new(\"{queryName}\", {name}));");
                break;
            case QueryKind.DeepObject:
                writer.Line(
                    $"{guard}foreach (var entry in {name}) " +
                    $"queryParameters.Add(new(\"{queryName}[\" + entry.Key + \"]\", entry.Value));");
                break;
            case QueryKind.Boolean:
                writer.Line(
                    $"{guard}queryParameters.Add(new(\"{queryName}\", " +
                    $"{(NonNullable(parameter) ? $"{name} ? \"true\" : \"false\"" : $"{name}.Value ? \"true\" : \"false\"")}));");
                break;
            case QueryKind.Integer:
            case QueryKind.Long:
                writer.Line(
                    $"{guard}queryParameters.Add(new(\"{queryName}\", " +
                    $"{(NonNullable(parameter) ? $"{name}.ToString(CultureInfo.InvariantCulture)" : $"{name}.Value.ToString(CultureInfo.InvariantCulture)")}));");
                break;
            case QueryKind.Json:
                writer.Line($"{guard}queryParameters.Add(new(\"{queryName}\", JsonQueryString({name})));");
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
                    writer.Line(
                        $"{guard}queryParameters.Add(new(\"{queryName}\", " +
                        $"{ArrayValue(parameter, name, separator)}));");
                }
                else
                {
                    writer.Line($"{guard}foreach (var entry in {name}) queryParameters.Add(new(\"{queryName}\", {ElementValue(parameter, "entry")}));");
                }

                break;
        }
    }

    /// <summary>
    /// Adds a query API key as one more pair, before the operation's own parameters, so a credential
    /// the document requires is sent the way an apiKey in the query is defined to be.
    /// </summary>
    private void WriteQueryCredential(CodeWriter writer, SecurityScheme scheme)
    {
        var property = _security!.Property(scheme);
        writer.Line(
            $"if ({property} is not null) queryParameters.Add(new(" +
            $"\"{Naming.Literal(scheme.ParameterName!)}\", {property}));");
    }

    /// <summary>
    /// Sends a header or cookie API key, and the colon-joined user and password of a Basic scheme,
    /// from the property the caller set. A bearer token is not written here: the scaffolded client's
    /// token constructor owns that header.
    /// </summary>
    private void WriteCredentialLines(CodeWriter writer, IReadOnlyList<SecurityScheme> credentials)
    {
        foreach (var scheme in credentials)
        {
            var property = _security!.Property(scheme);
            switch (scheme.Kind)
            {
                case SecurityKind.HeaderKey:
                    writer.Line(
                        $"if ({property} is not null) request.Headers.TryAddWithoutValidation(" +
                        $"\"{Naming.Literal(scheme.ParameterName!)}\", {property});");
                    break;
                case SecurityKind.Basic:
                    writer.Line(
                        $"if ({property} is not null) request.Headers.TryAddWithoutValidation(" +
                        $"\"Authorization\", \"Basic \" + Convert.ToBase64String(Encoding.UTF8.GetBytes({property})));");
                    break;
            }
        }
    }

    private static void WriteHeaders(CodeWriter writer, OperationPlan plan)
    {
        foreach (var (parameter, name) in plan.HeaderParameters)
        {
            writer.Line(
                $"{Guard(parameter, name)}request.Headers.TryAddWithoutValidation(" +
                $"\"{Naming.Literal(parameter.Name)}\", {HeaderValue(parameter, name)});");
        }
    }

    private void WriteCookies(
        CodeWriter writer,
        OperationPlan plan,
        IReadOnlyList<SecurityScheme> cookieKeys)
    {
        if (plan.CookieParameters.Count == 0 && cookieKeys.Count == 0)
        {
            return;
        }

        writer.Line("var cookies = new List<string>();");
        foreach (var scheme in cookieKeys)
        {
            var property = _security!.Property(scheme);
            var name = Naming.Literal(scheme.ParameterName + "=");
            writer.Line($"if ({property} is not null) cookies.Add(\"{name}\" + {property});");
        }

        foreach (var (parameter, name) in plan.CookieParameters)
        {
            var cookieName = Naming.Literal(parameter.Name);
            var kind = QueryTyping.KindOf(parameter.Schema);
            if (parameter.Explode && kind is QueryKind.StringArray
                or QueryKind.BooleanArray
                or QueryKind.IntegerArray
                or QueryKind.LongArray)
            {
                writer.Line(
                    $"{Guard(parameter, name)}foreach (var entry in {name}) " +
                    $"cookies.Add(\"{cookieName}=\" + {ElementValue(parameter, "entry")});");
            }
            else
            {
                writer.Line(
                    $"{Guard(parameter, name)}cookies.Add(\"{cookieName}=\" + " +
                    $"{HeaderValue(parameter, name)});");
            }
        }

        writer.Line("if (cookies.Count > 0) request.Headers.TryAddWithoutValidation(\"Cookie\", string.Join(\"; \", cookies));");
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

    private static string HeaderValue(ParameterInfo parameter, string name) =>
        QueryTyping.KindOf(parameter.Schema) switch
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
            _ => ArrayValue(parameter, name, ","),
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

    private static string ArrayValue(ParameterInfo parameter, string name, string separator) =>
        QueryTyping.KindOf(parameter.Schema) switch
        {
            QueryKind.StringArray => $"string.Join(\"{Naming.Literal(separator)}\", {name})",
            QueryKind.BooleanArray =>
                $"string.Join(\"{Naming.Literal(separator)}\", {name}.Select(static entry => entry ? \"true\" : \"false\"))",
            _ => $"string.Join(\"{Naming.Literal(separator)}\", {name}.Select(static entry => entry.ToString(CultureInfo.InvariantCulture)))",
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
}