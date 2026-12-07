using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Everything needed to emit one operation, shared by the client partial class and the
/// <c>I&lt;Service&gt;Api</c> interface so both always describe the same signature.
/// </summary>
internal sealed class OperationPlan
{
    private OperationPlan(
        OperationInfo operation,
        string methodName,
        IReadOnlyList<(ParameterInfo Parameter, string Name)> pathParameters,
        IReadOnlyList<(ParameterInfo Parameter, string Name)> queryParameters,
        IReadOnlyList<(ParameterInfo Parameter, string Name)> headerParameters,
        IReadOnlyList<(ParameterInfo Parameter, string Name)> cookieParameters,
        (ParameterInfo Parameter, string Name, string Type)? queryString,
        string? bodyName,
        IReadOnlyList<MultipartPart> multipartParts,
        IReadOnlyList<FormField> formFields,
        string configureRequest,
        string cancellationToken,
        string progress,
        ResponseTypeInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings,
        IReadOnlyDictionary<ParameterInfo, string>? defaultNames,
        string? parametersType,
        string? responseHeadersType,
        IReadOnlyDictionary<ParameterInfo, string>? properties,
        HashSet<string> names,
        LinkCall? link)
    {
        Operation = operation;
        MethodName = methodName;
        PathParameters = pathParameters;
        QueryParameters = queryParameters;
        HeaderParameters = headerParameters;
        CookieParameters = cookieParameters;
        QueryString = queryString;
        BodyName = bodyName;
        MultipartParts = multipartParts;
        FormFields = formFields;
        ConfigureRequest = configureRequest;
        CancellationToken = cancellationToken;
        Progress = progress;
        Response = response;
        _typeName = typeName;
        _unionType = unionType;
        _typer = typer;
        _settings = settings;
        _defaultNames = defaultNames;
        _properties = properties;
        ParametersType = parametersType;
        ResponseHeadersType = responseHeadersType;
        _names = names;
        _link = link;
    }

    private readonly Func<string, string?> _typeName;
    private readonly Func<JsonElement, string?> _unionType;
    private readonly SchemaTyper _typer;
    private readonly CodeGenSettings _settings;

    /// <summary>
    /// The constant each hoisted long default is named by, so a signature carries a name instead of
    /// the value. Null when the caller hoists none.
    /// </summary>
    private readonly IReadOnlyDictionary<ParameterInfo, string>? _defaultNames;

    /// <summary>
    /// The property each grouped parameter is read by, keyed the way the default names are. Null
    /// when the operation's query and header parameters are direct arguments.
    /// </summary>
    private readonly IReadOnlyDictionary<ParameterInfo, string>? _properties;

    /// <summary>
    /// Every name the operation's signature holds, so a loop variable a body declares can be kept
    /// from shadowing one. Seeded with the locals the emitters declare.
    /// </summary>
    private readonly HashSet<string> _names;

    /// <summary>
    /// The arguments a response link supplies, or <see langword="null"/> for an operation the
    /// document declares. A linked plan carries the declaring response as its first argument and
    /// leaves the parameters the link fills out of its signature.
    /// </summary>
    private readonly LinkCall? _link;

    public OperationInfo Operation { get; }

    public string MethodName { get; }

    /// <summary>
    /// A copy of this plan that emits the same operation as the call a response link makes: the same
    /// route, body and answer, with the arguments the link supplies read from the response that
    /// declared it and left out of the signature. The caller supplies only the parameters no rule
    /// could read, which the remark names. <paramref name="sourceResponse"/> is the envelope of the
    /// response that declared the link, which the call takes as its first argument.
    /// </summary>
    public OperationPlan Linked(LinkFollowUp followUp, string sourceResponse)
    {
        var names = PathParameters
            .Concat(QueryParameters)
            .Concat(HeaderParameters)
            .Concat(CookieParameters)
            .ToDictionary(
                static item => item.Parameter,
                static item => item.Name);

        // A local keeps the argument's own name, so every emitter that already reads it writes the
        // same expression whether the caller or the response supplied the value.
        var locals = followUp.Arguments
            .Where(argument => names.ContainsKey(argument.Parameter))
            .ToDictionary(
                static argument => argument.Parameter,
                argument => names[argument.Parameter]);
        var bound = followUp.Arguments
            .Where(argument => locals.ContainsKey(argument.Parameter))
            .ToList();

        return new OperationPlan(
            Operation,
            followUp.MethodName,
            PathParameters,
            QueryParameters,
            HeaderParameters,
            CookieParameters,
            QueryString,
            BodyName,
            MultipartParts,
            FormFields,
            ConfigureRequest,
            CancellationToken,
            Progress,
            Response,
            _typeName,
            _unionType,
            _typer,
            _settings,
            _defaultNames,
            ParametersType,
            ResponseHeadersType,
            _properties,
            _names,
            new LinkCall(sourceResponse, bound, followUp.Unread, locals));
    }

    /// <summary>
    /// The envelope the declaring response is handed back as, which a linked plan takes as its first
    /// argument: the signature without the <c>Task</c> the asynchronous call returns.
    /// </summary>
    public string ResponseEnvelopeType =>
        Response.Signature.StartsWith("Task<", StringComparison.Ordinal)
            ? Response.Signature[5..^1]
            : Response.Signature;

    /// <summary>
    /// The record the query and header parameters are carried in, written as its C# type, or
    /// <see langword="null"/> when each of them is an argument of its own.
    /// </summary>
    public string? ParametersType { get; }

    /// <summary>
    /// The record the selected response's declared headers are read as, written as its C# type, or
    /// <see langword="null"/> when the response declares none. The envelope carries the wire text
    /// either way; this is the type the documentation points a caller at to read it typed.
    /// </summary>
    public string? ResponseHeadersType { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> PathParameters { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> QueryParameters { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> HeaderParameters { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> CookieParameters { get; }

    /// <summary>The 3.2 <c>querystring</c> parameter and the C# type its value is passed as.</summary>
    public (ParameterInfo Parameter, string Name, string Type)? QueryString { get; }

    public BodyKind BodyKind => Operation.Body?.Kind ?? BodyKind.Json;

    public string? BodyName { get; }

    /// <summary>
    /// The C# type the body argument is declared as: the serialized type when the body is one
    /// value, and otherwise the stream or string the content is written from.
    /// </summary>
    public string BodyType =>
        SerializedBodyType() ??
        (Operation.Body?.Kind == BodyKind.Binary ? "Stream" : "string");

    /// <summary>
    /// The expression the body value is written from: the argument itself, or its <c>Value</c>
    /// when an optional body's type is a value type, which C# writes as <c>Nullable</c>.
    /// </summary>
    public string BodyValue =>
        Operation.Body is { Required: false } && IsValueType(BodyType)
            ? $"{BodyName}.Value"
            : BodyName!;

    /// <summary>
    /// True for the C# words a body is declared as that are value types — the scalars
    /// <see cref="CsType.Scalar"/> names and the raw JSON a shape no model carries keeps. Every
    /// other body type is a class, so a <c>?</c> on it is a nullable reference.
    /// </summary>
    private static bool IsValueType(string type) =>
        type is "bool" or "int" or "long" or "double" or "JsonElement";

    /// <summary>
    /// The parts a multipart body is written as, in document order: one per schema property, or
    /// the single <c>files[0]</c> file part when the schema names none. Empty when the schema
    /// declares an empty <c>properties</c> map, so the form carries no part.
    /// </summary>
    public IReadOnlyList<MultipartPart> MultipartParts { get; }

    /// <summary>
    /// The fields an <c>application/x-www-form-urlencoded</c> body's <c>encoding</c> says more
    /// about than the form serialization assumes, in document order. Empty for every other body,
    /// and for a form whose document names no encoding, so the call carries no descriptors then.
    /// </summary>
    public IReadOnlyList<FormField> FormFields { get; }

    /// <summary>
    /// The loop variable one entry of the parameter named <paramref name="wireName"/> is read as:
    /// the parameter's own name with <c>Entry</c> after it, numbered when the method already holds
    /// that name. A loop named after its source keeps an emitted body from reading <c>item</c> for
    /// whichever array it happens to walk, and the numbering keeps it from shadowing an argument.
    /// </summary>
    public string EntryVariable(string wireName)
    {
        var stem = Naming.Camel(wireName).TrimStart('@') + "Entry";
        var candidate = stem;
        var suffix = 2;
        while (_names.Contains(candidate))
        {
            candidate = stem + suffix++.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    public string CancellationToken { get; }

    /// <summary>
    /// The name the caller's request hook argument is bound to. The hook runs once the message
    /// carries its URL, headers, cookie and body, and before it is sent.
    /// </summary>
    public string ConfigureRequest { get; }

    /// <summary>
    /// The name a progress-reporting method's <c>IProgress&lt;long&gt;</c> argument is bound to. Only
    /// a method whose body streams bytes — a binary body, or a multipart form with a file part —
    /// declares it, since no other body costs the copy a caller would want to watch.
    /// </summary>
    public string Progress { get; }

    /// <summary>
    /// True when the method's body carries bytes the transport copies: a binary body or a multipart
    /// form. Such a method takes the optional progress argument and wraps its content so the bytes
    /// are reported as they are written.
    /// </summary>
    public bool ReportsProgress => BodyKind == BodyKind.Binary || Operation.Body is { IsMultipart: true };

    public ResponseTypeInfo Response { get; }

    /// <summary>
    /// Builds one operation's plan: the argument names every parameter of the emitted method is
    /// bound to, the query string and body the request carries, and the answers a response asks for.
    /// </summary>
    public static OperationPlan Create(OperationPlanRequest request)
    {
        var operation = request.Operation;
        var methodName = request.MethodName;
        var typeName = request.TypeName;
        var unionType = request.UnionType;
        var typer = request.Typer;
        var settings = request.Settings ?? CodeGenSettings.Default;
        var defaultNames = request.DefaultNames;
        var parametersType = request.ParametersType;
        // The emitter declares these locals, so a parameter may not take the same name. A linked
        // plan hands its first argument the declaring response, so that name is kept too.
        var used = new HashSet<string>(StringComparer.Ordinal)
        {
            "queryParameters", "url", "request", "form", "result", "entry", "item", "cookies",
            "securityAlternative", "response",
        };
        if (parametersType is not null)
        {
            used.Add(ParameterGroup.Argument);
        }

        // A grouped parameter is read from the record instead of a local the method declares, so
        // the emitters write one expression either way.
        var properties = parametersType is null
            ? null
            : Properties(operation, parametersType);
        string Access(ParameterInfo parameter, string name) =>
            properties is not null && properties.TryGetValue(parameter, out var property)
                ? $"{ParameterGroup.Argument}.{property}"
                : name;

        var pathParameters = operation.PathParameters
            .Select(parameter => (Parameter: parameter, Name: Unique(Naming.Camel(parameter.Name), used)))
            .ToList();
        var queryParameters = operation.QueryParameters
            .Select(parameter => (
                Parameter: parameter,
                Name: Access(parameter, Unique(Naming.Camel(parameter.Name), used))))
            .ToList();

        var headerParameters = operation.HeaderParameters
            .Select(parameter => (Parameter: parameter, Name: Access(
                parameter, Unique(Naming.Camel(parameter.Name), used))))
            .ToList();
        var cookieParameters = operation.CookieParameters
            .Select(parameter => (Parameter: parameter, Name: Unique(Naming.Camel(parameter.Name), used)))
            .ToList();

        (ParameterInfo Parameter, string Name, string Type)? queryString = null;
        if (operation.QueryStringParameter is { } queryStringParameter)
        {
            if (SchemaTypes.Reference(queryStringParameter.Schema) is { } reference)
            {
                typeName(reference);
            }

            var type = SchemaTypes.Name(queryStringParameter.Schema) == "string" ||
                queryStringParameter.Schema.ValueKind == JsonValueKind.Undefined
                    ? "string?"
                    : "JsonElement?";
            queryString = (
                queryStringParameter,
                Unique(Naming.Camel(queryStringParameter.Name), used),
                type);
        }

        string? bodyName = null;
        if (operation.Body is { IsMultipart: false })
        {
            bodyName = Unique("body", used);
        }

        var multipartParts = operation.Body is { IsMultipart: true } multipart
            ? MultipartPlan.Read(multipart, typer, settings, used)
            : new List<MultipartPart>();

        var formFields = operation.Body is { Kind: BodyKind.Form } form
            ? FormFieldPlan.Read(form)
            : new List<FormField>();

        return new OperationPlan(
            operation,
            methodName,
            pathParameters,
            queryParameters,
            headerParameters,
            cookieParameters,
            queryString,
            bodyName,
            multipartParts,
            formFields,
            Unique("configureRequest", used),
            Unique("cancellationToken", used),
            Unique("progress", used),
            ResponseTyping.Response(operation.Response, typeName, unionType, typer, settings),
            typeName,
            unionType,
            typer,
            settings,
            defaultNames,
            parametersType,
            request.ResponseHeadersType,
            properties,
            used,
            null);
    }

    /// <summary>The property each of an operation's grouped parameters is read by.</summary>
    private static Dictionary<ParameterInfo, string> Properties(OperationInfo operation, string recordName) =>
        ParameterGroup.Members(operation, recordName)
            .ToDictionary(
                static member => member.Parameter,
                static member => member.Property,
                (IEqualityComparer<ParameterInfo>)ReferenceEqualityComparer.Instance);

    public CodeWriter WriteDocumentation(CodeWriter writer)
    {
        var summary = string.IsNullOrWhiteSpace(Operation.Summary)
            ? $"Sends {Operation.Verb.ToUpperInvariant()} {Operation.Path}."
            : Operation.Summary;
        writer = writer.WithLine($"/// <summary>{Naming.Summary(summary)}</summary>");

        // The document points a reader at its own prose when it writes externalDocs on the operation
        // or on a tag the operation carries; the loader settled which URL that is.
        if (Operation.ExternalDocs is { } externalDocs)
        {
            writer = writer.WithLine(
                $"/// <remarks>See <see href=\"{Naming.Xml(externalDocs)}\">the API documentation</see>.</remarks>");
        }

        if (_link is not null)
        {
            writer = writer.WithLine(
                "/// <param name=\"response\">The response the link was declared on, read for the " +
                "arguments it supplies.</param>");
        }

        foreach (var (parameter, name) in PathParameters.Where(item => Free(item.Parameter)))
        {
            writer = WriteParameter(writer, parameter, name);
        }

        if (Operation.Body is { IsMultipart: true })
        {
            if (MultipartParts.Count == 1 && MultipartParts[0].Kind == MultipartPartKind.File)
            {
                // The one-file body reads as an attachment upload, which is what it is; naming the
                // part would only repeat the property name the document gave it.
                writer = writer.WithLine($"/// <param name=\"{MultipartParts[0].Parameter.TrimStart('@')}\">Content of the attachment to upload.</param>");
                writer = writer.WithLine($"/// <param name=\"{MultipartParts[0].FileNameParameter!.TrimStart('@')}\">File name sent with the attachment.</param>");
            }
            else
            {
                foreach (var part in MultipartParts)
                {
                    writer = WritePartDocumentation(writer, part);
                }
            }
        }
        else if (BodyName is not null)
        {
            var description = Operation.Body is { IsSequence: true } sequence
                ? SequenceEntries(sequence)
                : "The request body.";
            writer = writer.WithLine(
                Examples.Sentence(Operation.Body?.Example) is { } bodyExample
                    ? $"/// <param name=\"{BodyName}\">{description} {bodyExample}</param>"
                    : $"/// <param name=\"{BodyName}\">{description}</param>");
        }

        if (ParametersType is not null)
        {
            writer = writer.WithLine(
                $"/// <param name=\"{ParameterGroup.Argument}\">The query and header parameters " +
                "of the operation.</param>");
        }
        else
        {
            foreach (var (parameter, name) in QueryParameters.Where(item => Free(item.Parameter)))
            {
                writer = WriteParameter(writer, parameter, name);
            }

            foreach (var (parameter, name) in HeaderParameters.Where(item => Free(item.Parameter)))
            {
                writer = WriteParameter(writer, parameter, name);
            }
        }

        foreach (var (parameter, name) in CookieParameters.Where(item => Free(item.Parameter)))
        {
            writer = WriteParameter(writer, parameter, name);
        }

        if (QueryString is { } queryString && Free(queryString.Parameter))
        {
            writer = WriteParameter(writer, queryString.Parameter, queryString.Name);
        }

        if (ReportsProgress)
        {
            writer = writer.WithLine(
                $"/// <param name=\"{Progress}\">Reports the bytes of the body that have been sent, or null to send without progress.</param>");
        }

        writer = writer.WithLine(
            $"/// <param name=\"{ConfigureRequest}\">Amends the request message before it is sent.</param>");
        writer = writer.WithLine($"/// <param name=\"{CancellationToken}\">The token that cancels the request.</param>");
        writer = writer.WithLine(Returns());

        writer = writer.WithLine($"/// <remarks>{Remarks()}</remarks>");
        return writer;
    }

    /// <summary>
    /// How a sequential body's entries are written, read from the media type's prefix and item
    /// encodings: the entries a prefix encodes together and the media type each remaining entry
    /// carries. A media type that declares neither still says the body is a sequence of entries.
    /// </summary>
    private static string SequenceEntries(BodyInfo body)
    {
        var prefixed = body.PrefixEncoding.ValueKind == JsonValueKind.Array
            ? body.PrefixEncoding.GetArrayLength()
            : 0;
        var sentence = prefixed switch
        {
            0 => "The request body is a sequence of entries.",
            1 => "The request body is a sequence of entries, the first of which is written with the prefix encoding.",
            _ => $"The request body is a sequence of entries, the first {prefixed} of which are written with the prefix encoding.",
        };

        return body.ItemEncoding.ValueKind == JsonValueKind.Object &&
            body.ItemEncoding.TryGetProperty("contentType", out var contentType) &&
            contentType.ValueKind == JsonValueKind.String &&
            contentType.GetString() is { } mediaType
                ? $"{sentence} Each remaining entry is written as {Naming.Xml(mediaType)}."
                : sentence;
    }

    /// <summary>
    /// The remarks line: the call the method sends, and — when the selected response declares
    /// headers — the record that reads them typed, which is how a caller reaches it from the method
    /// that answered with them.
    /// </summary>
    private string Remarks()
    {
        var call = $"HTTP {Operation.Verb.ToUpperInvariant()} {Naming.Xml(Operation.Path)}.";
        var text = ResponseHeadersType is { } headers
            ? $"{call} The response headers are read as <see cref=\"{_settings.Contract(headers)}\"/>."
            : call;
        return _link is null ? text : text + " " + LinkRemarks(_link);
    }

    /// <summary>
    /// What a linked call reads for itself and what it leaves the caller: each supplied argument
    /// named with the value it comes from, and each parameter the generator could not evaluate named
    /// with the value the link writes, so the caller knows why it is still an argument.
    /// </summary>
    private static string LinkRemarks(LinkCall link)
    {
        var parts = new List<string>();
        if (link.Arguments.Count > 0)
        {
            parts.Add(
                "The link supplies " +
                string.Join(
                    ", ",
                    link.Arguments.Select(argument =>
                        $"<c>{Naming.Xml(argument.Parameter.Name)}</c> as " +
                        $"<c>{Naming.Xml(argument.Expression.TrimEnd('!'))}</c>")) +
                ".");
        }

        parts.AddRange(link.Unread.Select(unread =>
            $"The link supplies <c>{Naming.Xml(unread.Name)}</c> as <c>{Naming.Xml(unread.Value)}</c>, " +
            "which the generated code cannot read from the response, so the caller passes it."));

        return string.Join(" ", parts);
    }

    /// <summary>
    /// The <c>returns</c> line: the selected response's own description when the document writes
    /// one, read as prose so its markup cannot break the comment, and otherwise the fixed sentence
    /// that says what every method hands back.
    /// </summary>
    private string Returns()
    {
        if (!string.IsNullOrWhiteSpace(Operation.Response.Description))
        {
            return $"/// <returns>{Naming.Summary(Operation.Response.Description)}</returns>";
        }

        return Response.Kind == ResponseKind.Void
            ? "/// <returns>The status code and headers of the response; a non-success status carries an ApiError in <see cref=\"ApiResponse.Error\"/> instead of throwing.</returns>"
            : "/// <returns>The response body with its status code and headers; a non-success status carries an ApiError in <see cref=\"ApiResponse.Error\"/> instead of throwing.</returns>";
    }

    /// <summary>
    /// The client's copy of the operation's description: the interface writes the text, so the
    /// implementation inherits it and keeps only the route beside it.
    /// </summary>
    public CodeWriter WriteInheritedDocumentation(CodeWriter writer, string interfaceName)
    {
        writer = writer.WithLine($"/// <inheritdoc cref=\"{interfaceName}.{MethodName}\"/>");
        return writer.WithLine($"/// <remarks>HTTP {Operation.Verb.ToUpperInvariant()} {Naming.Xml(Operation.Path)}.</remarks>");
    }

    /// <summary>
    /// Documents a parameter with the text the document gives it and the example it writes. A
    /// parameter it does neither for keeps an empty tag: the signature already spells the name out,
    /// and a member that documents one parameter must name them all.
    /// </summary>
    private static CodeWriter WriteParameter(CodeWriter writer, ParameterInfo parameter, string name)
    {
        var escaped = name.TrimStart('@');
        return writer.WithLine(Describe(parameter) is { } description
            ? $"/// <param name=\"{escaped}\">{description}</param>"
            : $"/// <param name=\"{escaped}\"/>");
    }

    private static string? Describe(ParameterInfo parameter)
    {
        var description = string.IsNullOrWhiteSpace(parameter.Description)
            ? null
            : Naming.Summary(parameter.Description);
        var example = Examples.Sentence(parameter.Example);
        return (description, example) switch
        {
            (null, null) => null,
            (null, _) => example,
            (_, null) => description,
            _ => $"{description} {example}",
        };
    }

    /// <summary>
    /// True when the caller supplies the parameter: every parameter of an operation the document
    /// declares, and of a linked call the ones no rule could read off the response.
    /// </summary>
    private bool Free(ParameterInfo parameter) => _link?.Binds(parameter) != true;

    /// <summary>
    /// The locals a linked call declares before it sends: each supplied argument read from the
    /// response into the name the operation's own emitters already use for it.
    /// </summary>
    public IEnumerable<string> LinkLocals =>
        _link is null
            ? Enumerable.Empty<string>()
            : _link.Arguments.Select(argument =>
                $"var {_link.Locals[argument.Parameter]} = {argument.Expression};");

    public List<string> ParameterLines()
    {
        var signature = new List<string>();

        // A linked plan takes the response the link was declared on first, so a caller that holds an
        // answer can follow it without rebuilding the arguments the answer already carries.
        if (_link is not null)
        {
            signature.Add($"{_link.ResponseType} response");
        }

        var optional = new List<(string Line, bool Required)>();
        signature.AddRange(PathParameters
            .Where(item => Free(item.Parameter))
            .Select(item => PathParameter(item.Parameter, item.Name)));

        if (Operation.Body is { IsMultipart: true })
        {
            // C# puts required parameters before optional ones; keep the document order inside each.
            signature.AddRange(MultipartParts
                .Where(static part => part.Required)
                .SelectMany(MultipartPlan.Lines));
            // An optional part keeps its place ahead of the query and header parameters, so a call
            // site that passed it positionally still does; a required query parameter still sorts
            // ahead of it.
            optional.AddRange(MultipartParts
                .Where(static part => !part.Required)
                .SelectMany(MultipartPlan.Lines)
                .Select(static line => (line, Required: false)));
        }
        else if (Operation.Body is { } body)
        {
            if (body.Required)
            {
                signature.Add($"{BodyType} {BodyName}");
            }
            else
            {
                // An optional body keeps its argument, defaulted and sorted with the other optional
                // ones, so a required parameter still precedes it.
                optional.Add(($"{BodyType}? {BodyName} = null", Required: false));
            }
        }
        if (ParametersType is not null)
        {
            // The record replaces the direct arguments, and it is required, so it comes before
            // every optional part.
            signature.Add($"{_settings.Contract(ParametersType)} {ParameterGroup.Argument}");
        }
        else
        {
            optional.AddRange(QueryParameters
                .Where(item => Free(item.Parameter))
                .Select(item => (QueryParameter(item.Parameter, item.Name), item.Parameter.Required)));
            optional.AddRange(HeaderParameters
                .Where(item => Free(item.Parameter))
                .Select(item => (QueryParameter(item.Parameter, item.Name), item.Parameter.Required)));
        }

        optional.AddRange(CookieParameters
            .Where(item => Free(item.Parameter))
            .Select(item => (QueryParameter(item.Parameter, item.Name), item.Parameter.Required)));
        if (QueryString is { } queryString && Free(queryString.Parameter))
        {
            optional.Add((QueryStringLine(queryString), queryString.Parameter.Required));
        }

        // C# puts required parameters before optional ones; keep the document order inside each.
        signature.AddRange(optional
            .OrderBy(static item => item.Required ? 0 : 1)
            .Select(static item => item.Line));
        if (ReportsProgress)
        {
            signature.Add($"IProgress<long>? {Progress} = null");
        }

        signature.Add($"Action<HttpRequestMessage>? {ConfigureRequest} = null");
        signature.Add($"CancellationToken {CancellationToken} = default");
        return signature;
    }

    /// <summary>
    /// The C# types this operation hands to the serializer: a JSON or form body, every multipart
    /// part written as JSON, and the body it reads back. A type listed here is a root type the
    /// generated serializer context has to name.
    /// </summary>
    public IEnumerable<string> SerializedTypes()
    {
        if (SerializedBodyType() is { } body)
        {
            yield return body;
        }

        if (Operation.Body is { IsMultipart: true })
        {
            foreach (var part in MultipartParts)
            {
                yield return part.Type;
            }
        }

        if (Response.Kind is ResponseKind.Single or ResponseKind.Array)
        {
            yield return Response.Element;
        }
    }

    /// <summary>
    /// The C# type the body parameter is declared as when the body is one serialized value, or
    /// <see langword="null"/> for a stream, a string or a multipart form: those are written as
    /// content, not through the serializer.
    /// </summary>
    private string? SerializedBodyType() =>
        Operation.Body is { } body && !body.IsMultipart
            ? body.Kind switch
            {
                BodyKind.Binary or BodyKind.Text or BodyKind.Other => null,
                _ => ResponseTyping.RequestBody(body, _typeName, _unionType, _typer, _settings),
            }
            : null;

    /// <summary>
    /// The method's name: the document's <c>operationId</c> when it writes one, and the verb plus the
    /// path otherwise. Every name ends in <c>Async</c> once, so an id that already ends in it is not
    /// doubled, and an id no identifier can be built from — one with no letter or digit — falls back
    /// the same way. Uniqueness is not decided here; <see cref="OperationNaming"/> numbers a name two
    /// operations would share.
    /// </summary>
    public static string BuildMethodName(OperationInfo operation)
    {
        var stem = OperationId(operation.OperationId) ?? VerbPrefix(operation.Verb) + RouteSuffix(operation.Path);
        return stem.EndsWith("Async", StringComparison.Ordinal) ? stem : stem + "Async";
    }

    /// <summary>The name an <c>operationId</c> gives the method, or null when it gives none.</summary>
    private static string? OperationId(string? operationId) =>
        operationId is not null && operationId.Any(char.IsLetterOrDigit)
            ? Naming.Pascal(operationId)
            : null;

    private static string VerbPrefix(string verb) => verb switch
    {
        "get" => "Get",
        "post" => "Post",
        "put" => "Put",
        "patch" => "Patch",
        "delete" => "Delete",
        "options" => "Options",
        "head" => "Head",
        "trace" => "Trace",
        "query" => "Query",
        // additionalOperations keys are sent as written, for example "COPY".
        _ => Naming.Pascal(verb.ToLowerInvariant()),
    };

    private static string RouteSuffix(string path) =>
        string.Concat(path
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(RouteTemplate.Name));

    /// <summary>
    /// The signature line a path parameter takes. A path parameter is required by the document —
    /// the route cannot be written without it — so it carries no default and no <c>?</c>, and its
    /// style only decides how the value is written into the template.
    /// </summary>
    private static string PathParameter(ParameterInfo parameter, string name) =>
        $"{QueryTyping.Type(QueryTyping.KindOf(parameter)).TrimEnd('?')} {name}";

    private string QueryParameter(ParameterInfo parameter, string name)
    {
        if (SchemaTypes.Reference(parameter.Schema) is { } reference)
        {
            // A parameter value is not a type name, so the lookup only records the reference.
            _typeName(reference);
        }

        var kind = QueryTyping.KindOf(parameter);
        var type = QueryTyping.Type(kind);

        // A default would make a required parameter optional, so it is dropped rather than emitted
        // ahead of the other required parameters. A document that allows a null value keeps the
        // nullable type: the argument must still be supplied, but it may be null.
        if (parameter.Required)
        {
            return parameter.Nullable ? $"{type} {name}" : $"{type.TrimEnd('?')} {name}";
        }

        return $"{type} {name} = {SignatureDefault(parameter, kind)}";
    }

    /// <summary>The default the signature carries: a hoisted constant's name, or the value itself.</summary>
    private string SignatureDefault(ParameterInfo parameter, QueryKind kind) =>
        DefaultName(parameter) is { } name
            ? $"{ParameterDefaults.ClassName}.{name}"
            : QueryTyping.Default(parameter, kind);

    /// <summary>The constant a hoisted long default is named by, if the caller hoisted this one.</summary>
    private string? DefaultName(ParameterInfo parameter) =>
        _defaultNames is not null && _defaultNames.TryGetValue(parameter, out var name) ? name : null;

    private static string QueryStringLine((ParameterInfo Parameter, string Name, string Type) query)
    {
        if (query.Parameter.Required)
        {
            return query.Parameter.Nullable
                ? $"{query.Type} {query.Name}"
                : $"{query.Type.TrimEnd('?')} {query.Name}";
        }

        return $"{query.Type} {query.Name} = null";
    }

    private static CodeWriter WritePartDocumentation(CodeWriter writer, MultipartPart part)
    {
        var name = Naming.Xml(part.Name);
        var parameter = part.Parameter.TrimStart('@');
        if (part.Kind == MultipartPartKind.File)
        {
            return writer
                .WithLine($"/// <param name=\"{parameter}\">Content of the <c>{name}</c> part.</param>")
                .WithLine($"/// <param name=\"{part.FileNameParameter!.TrimStart('@')}\">File name sent with the <c>{name}</c> part.</param>");
        }

        if (part.Kind == MultipartPartKind.Many)
        {
            return writer.WithLine((part.Explode, part.ItemKind) switch
            {
                (true, _) => $"/// <param name=\"{parameter}\">The <c>{name}</c> parts, one per entry.</param>",
                (false, MultipartPartKind.Json) =>
                    $"/// <param name=\"{parameter}\">The <c>{name}</c> part, the array as one JSON value.</param>",
                _ => $"/// <param name=\"{parameter}\">The <c>{name}</c> part, its entries comma-joined.</param>",
            });
        }

        return writer.WithLine($"/// <param name=\"{parameter}\">The <c>{name}</c> part.</param>");
    }

    private static string Unique(string name, HashSet<string> used)
    {
        var candidate = name;
        var suffix = 2;
        while (!used.Add(candidate))
        {
            candidate = name + suffix++.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }
}