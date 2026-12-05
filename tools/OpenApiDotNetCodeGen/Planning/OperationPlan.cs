using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

internal enum ResponseKind
{
    Void,
    Single,
    Array,
    Text,
    Binary,
}

internal readonly record struct ResponseTypeInfo(ResponseKind Kind, string Element, string Signature)
{
    /// <summary>
    /// True when the selected response declares headers, so the signature names an
    /// <c>ApiResponse</c> envelope rather than the body alone.
    /// </summary>
    public bool HasHeaders { get; init; }
}

/// <summary>
/// Everything needed to emit one operation, shared by the client partial class and the
/// <c>I&lt;Service&gt;Api</c> interface so both always describe the same signature.
/// </summary>
internal sealed class OperationPlan
{
    private OperationPlan(
        OperationInfo operation,
        string methodName,
        List<(ParameterInfo Parameter, string Name)> pathParameters,
        List<(ParameterInfo Parameter, string Name)> queryParameters,
        List<(ParameterInfo Parameter, string Name)> headerParameters,
        List<(ParameterInfo Parameter, string Name)> cookieParameters,
        (ParameterInfo Parameter, string Name, string Type)? queryString,
        string? bodyName,
        IReadOnlyList<MultipartPart> multipartParts,
        string cancellationToken,
        ResponseTypeInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings,
        IReadOnlyDictionary<ParameterInfo, string>? defaultNames)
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
        CancellationToken = cancellationToken;
        Response = response;
        _typeName = typeName;
        _unionType = unionType;
        _typer = typer;
        _settings = settings;
        _defaultNames = defaultNames;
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

    public OperationInfo Operation { get; }

    public string MethodName { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> PathParameters { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> QueryParameters { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> HeaderParameters { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> CookieParameters { get; }

    /// <summary>The 3.2 <c>querystring</c> parameter and the C# type its value is passed as.</summary>
    public (ParameterInfo Parameter, string Name, string Type)? QueryString { get; }

    public BodyKind BodyKind => Operation.Body?.Kind ?? BodyKind.Json;

    public string? BodyName { get; }

    /// <summary>
    /// The parts a multipart body is written as, in document order: one per schema property, or
    /// the single <c>files[0]</c> file part when the schema names none. Empty when the schema
    /// declares an empty <c>properties</c> map, so the form carries no part.
    /// </summary>
    public IReadOnlyList<MultipartPart> MultipartParts { get; }

    public string CancellationToken { get; }

    public ResponseTypeInfo Response { get; }

    public static OperationPlan Create(
        OperationInfo operation,
        string methodName,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings? settings = null,
        IReadOnlyDictionary<ParameterInfo, string>? defaultNames = null)
    {
        settings ??= CodeGenSettings.Default;
        var pathParameters = new List<(ParameterInfo Parameter, string Name)>();
        var queryParameters = new List<(ParameterInfo Parameter, string Name)>();
        // The emitter declares these locals, so a parameter may not take the same name.
        var used = new HashSet<string>(StringComparer.Ordinal)
        {
            "queryParameters", "url", "request", "form", "result", "entry", "item", "cookies",
        };

        foreach (var parameter in operation.PathParameters)
        {
            pathParameters.Add((parameter, Unique(Naming.Camel(parameter.Name), used)));
        }

        foreach (var parameter in operation.QueryParameters)
        {
            queryParameters.Add((parameter, Unique(Naming.Camel(parameter.Name), used)));
        }

        var headerParameters = operation.HeaderParameters
            .Select(parameter => (Parameter: parameter, Name: Unique(Naming.Camel(parameter.Name), used)))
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
            ? ReadParts(multipart, typer, settings, used)
            : new List<MultipartPart>();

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
            Unique("cancellationToken", used),
            ResponseType(operation.Response, typeName, unionType, typer, settings),
            typeName,
            unionType,
            typer,
            settings,
            defaultNames);
    }

    public void WriteDocumentation(CodeWriter writer)
    {
        var summary = string.IsNullOrWhiteSpace(Operation.Summary)
            ? $"Sends {Operation.Verb.ToUpperInvariant()} {Operation.Path}."
            : Operation.Summary;
        writer.Line($"/// <summary>{Naming.Summary(summary)}</summary>");

        foreach (var (parameter, name) in PathParameters)
        {
            WriteParameter(writer, parameter, name);
        }

        if (Operation.Body is { IsMultipart: true })
        {
            if (MultipartParts.Count == 1 && MultipartParts[0].Kind == MultipartPartKind.File)
            {
                // The one-file body reads as an attachment upload, which is what it is; naming the
                // part would only repeat the property name the document gave it.
                writer.Line($"/// <param name=\"{MultipartParts[0].Parameter.TrimStart('@')}\">Content of the attachment to upload.</param>");
                writer.Line($"/// <param name=\"{MultipartParts[0].FileNameParameter!.TrimStart('@')}\">File name sent with the attachment.</param>");
            }
            else
            {
                foreach (var part in MultipartParts)
                {
                    WritePartDocumentation(writer, part);
                }
            }
        }
        else if (BodyName is not null)
        {
            writer.Line($"/// <param name=\"{BodyName}\">The request body.</param>");
        }

        foreach (var (parameter, name) in QueryParameters)
        {
            WriteParameter(writer, parameter, name);
        }

        foreach (var (parameter, name) in HeaderParameters)
        {
            WriteParameter(writer, parameter, name);
        }

        foreach (var (parameter, name) in CookieParameters)
        {
            WriteParameter(writer, parameter, name);
        }

        if (QueryString is { } queryString)
        {
            WriteParameter(writer, queryString.Parameter, queryString.Name);
        }

        writer.Line($"/// <param name=\"{CancellationToken}\">The token that cancels the request.</param>");
        if (Response.HasHeaders)
        {
            writer.Line(Response.Kind == ResponseKind.Void
                ? "/// <returns>The response headers the document declares.</returns>"
                : "/// <returns>The body and the response headers the document declares.</returns>");
        }

        writer.Line($"/// <remarks>HTTP {Operation.Verb.ToUpperInvariant()} {Naming.Xml(Operation.Path)}.</remarks>");
    }

    /// <summary>
    /// The client's copy of the operation's description: the interface writes the text, so the
    /// implementation inherits it and keeps only the route beside it.
    /// </summary>
    public void WriteInheritedDocumentation(CodeWriter writer, string interfaceName)
    {
        writer.Line($"/// <inheritdoc cref=\"{interfaceName}.{MethodName}\"/>");
        writer.Line($"/// <remarks>HTTP {Operation.Verb.ToUpperInvariant()} {Naming.Xml(Operation.Path)}.</remarks>");
    }

    /// <summary>
    /// Documents a parameter with the text the document gives it. A parameter it does not describe
    /// keeps an empty tag: the signature already spells the name out, and a member that documents
    /// one parameter must name them all.
    /// </summary>
    private static void WriteParameter(CodeWriter writer, ParameterInfo parameter, string name)
    {
        var escaped = name.TrimStart('@');
        writer.Line(Describe(parameter) is { } description
            ? $"/// <param name=\"{escaped}\">{description}</param>"
            : $"/// <param name=\"{escaped}\"/>");
    }

    private static string? Describe(ParameterInfo parameter) =>
        string.IsNullOrWhiteSpace(parameter.Description)
            ? null
            : Naming.Summary(parameter.Description);

    public List<string> ParameterLines()
    {
        var signature = new List<string>();
        signature.AddRange(PathParameters.Select(static item => $"string {item.Name}"));

        if (Operation.Body is { IsMultipart: true })
        {
            // C# puts required parameters before optional ones; keep the document order inside each.
            signature.AddRange(MultipartParts
                .Where(static part => part.Required)
                .SelectMany(PartLines));
        }
        else if (Operation.Body is { } body)
        {
            var type = body.Kind switch
            {
                BodyKind.Binary => "Stream",
                BodyKind.Text or BodyKind.Other => "string",
                _ => RequestBodyType(body, _typeName, _unionType, _typer, _settings),
            };
            signature.Add($"{type} {BodyName}");
        }

        var optional = new List<(string Line, bool Required)>();
        if (Operation.Body is { IsMultipart: true })
        {
            // An optional part is sorted with the other optional parameters, so a required query,
            // header or cookie parameter still comes before it.
            optional.AddRange(MultipartParts
                .Where(static part => !part.Required)
                .SelectMany(PartLines)
                .Select(static line => (line, Required: false)));
        }

        optional.AddRange(QueryParameters.Select(item =>
            (QueryParameter(item.Parameter, item.Name), item.Parameter.Required)));
        optional.AddRange(HeaderParameters.Select(item =>
            (QueryParameter(item.Parameter, item.Name), item.Parameter.Required)));
        optional.AddRange(CookieParameters.Select(item =>
            (QueryParameter(item.Parameter, item.Name), item.Parameter.Required)));
        if (QueryString is { } queryString)
        {
            optional.Add((QueryStringLine(queryString), queryString.Parameter.Required));
        }

        // C# puts required parameters before optional ones; keep the document order inside each.
        signature.AddRange(optional
            .OrderBy(static item => item.Required ? 0 : 1)
            .Select(static item => item.Line));
        signature.Add($"CancellationToken {CancellationToken} = default");
        return signature;
    }

    public static string BuildMethodName(OperationInfo operation)
    {
        var builder = new StringBuilder(operation.Verb switch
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
            _ => Naming.Pascal(operation.Verb.ToLowerInvariant()),
        });

        foreach (var segment in operation.Path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            builder.Append(RouteTemplate.Name(segment));
        }

        builder.Append("Async");
        return builder.ToString();
    }

    private string QueryParameter(ParameterInfo parameter, string name)
    {
        if (SchemaTypes.Reference(parameter.Schema) is { } reference)
        {
            // A parameter value is not a type name, so the lookup only records the reference.
            _typeName(reference);
        }

        var kind = QueryKindOf(parameter);
        var type = kind switch
        {
            QueryKind.Boolean => "bool?",
            QueryKind.Integer => "int?",
            QueryKind.Long => "long?",
            QueryKind.StringArray => "IReadOnlyList<string>?",
            QueryKind.BooleanArray => "IReadOnlyList<bool>?",
            QueryKind.IntegerArray => "IReadOnlyList<int>?",
            QueryKind.LongArray => "IReadOnlyList<long>?",
            QueryKind.Json => "JsonElement?",
            QueryKind.DeepObject => "IReadOnlyDictionary<string, string?>?",
            _ => "string?",
        };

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
            : DefaultValue(parameter, kind);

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

    /// <summary>
    /// The C# default an optional parameter carries: the document's scalar default as the constant
    /// the signature can hold, or <c>null</c> when the document names none or names one the
    /// parameter's type cannot express — an object, an array, or an integer out of range.
    /// </summary>
    private static string DefaultValue(ParameterInfo parameter, QueryKind kind) =>
        DefaultExpression(parameter, kind) ?? "null";

    /// <summary>
    /// The C# expression an optional parameter's default carries, or <see langword="null"/> when the
    /// document names none or names one the signature cannot hold.
    /// </summary>
    internal static string? DefaultExpression(ParameterInfo parameter, QueryKind kind)
    {
        if (SchemaTypes.Reference(parameter.Schema) is not null ||
            parameter.Schema.ValueKind != JsonValueKind.Object ||
            !parameter.Schema.TryGetProperty("default", out var value))
        {
            return null;
        }

        return kind switch
        {
            QueryKind.Boolean when value.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                value.GetBoolean() ? "true" : "false",
            QueryKind.Integer when value.TryGetInt32(out var number) =>
                number.ToString(CultureInfo.InvariantCulture),
            QueryKind.Long when value.TryGetInt64(out var wide) =>
                $"{wide.ToString(CultureInfo.InvariantCulture)}L",
            QueryKind.String when value.ValueKind == JsonValueKind.String &&
                value.GetString() is { } text =>
                $"\"{Naming.Literal(text)}\"",
            // A number is carried as text when its schema names no integer kind: the raw JSON text
            // is the value the document writes on the wire.
            QueryKind.String when value.ValueKind == JsonValueKind.Number =>
                $"\"{Naming.Literal(value.GetRawText())}\"",
            _ => null,
        };
    }

    /// <summary>
    /// How a query parameter is typed, defaulted and serialized. Arrays are sent one entry per
    /// value (<c>?tag=a&amp;tag=b</c>), the default form/explode pair of both OpenAPI versions.
    /// </summary>
    internal enum QueryKind
    {
        String,
        Boolean,
        Integer,
        Long,
        StringArray,
        BooleanArray,
        IntegerArray,
        LongArray,

        /// <summary>
        /// A <c>deepObject</c> query parameter: the caller supplies one string per member and the
        /// emitter writes <c>name[key]=value</c> for each. The style decides the carrier, so an
        /// object, a map or a schema of another shape is read the same way — the pair is the wire
        /// shape and only the caller knows which keys the filter holds.
        /// </summary>
        DeepObject,

        /// <summary>A reference that names no component schema, carried as <c>JsonElement</c>.</summary>
        Json,
    }

    /// <summary>
    /// The kind a parameter is carried as. The <c>deepObject</c> style is the one query style that
    /// expands into a pair per member, so it is answered before the schema decides the type.
    /// </summary>
    internal static QueryKind QueryKindOf(ParameterInfo parameter) =>
        parameter.In == "query" && parameter.Style == "deepObject"
            ? QueryKind.DeepObject
            : QueryKindOf(parameter.Schema);

    internal static QueryKind QueryKindOf(JsonElement schema)
    {
        // The loader follows a parameter schema's $ref to the component schema it names, so a
        // reference still here names none: the value has no shape to read and is passed as JSON.
        if (SchemaTypes.Reference(schema) is not null)
        {
            return QueryKind.Json;
        }

        if (SchemaType(schema) == "array")
        {
            var items = schema.ValueKind == JsonValueKind.Object &&
                schema.TryGetProperty("items", out var element)
                ? element
                : default;
            return SchemaType(items) switch
            {
                "boolean" => QueryKind.BooleanArray,
                "integer" => Format(items) == "int64" ? QueryKind.LongArray : QueryKind.IntegerArray,
                _ => QueryKind.StringArray,
            };
        }

        return SchemaType(schema) switch
        {
            "boolean" => QueryKind.Boolean,
            "integer" => Format(schema) == "int64" ? QueryKind.Long : QueryKind.Integer,
            _ => QueryKind.String,
        };
    }

    private static string RequestBodyType(
        BodyInfo body,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        if (body.Schema.ValueKind == JsonValueKind.Object)
        {
            if (SchemaTypes.Reference(body.Schema) is { } reference &&
                typeName(reference) is { } named)
            {
                return Contract(named, settings);
            }

            // An inline object body is registered as a model of its own by the loader.
            if (body.Kind == BodyKind.Json &&
                SchemaTypes.Name(body.Schema) == "array" &&
                body.Schema.TryGetProperty("items", out var items))
            {
                if (ArrayElement(items, typeName, unionType, body.Model) is { } element)
                {
                    return $"List<{Contract(element, settings)}>";
                }
            }

            if (body.Model is { } inline)
            {
                return Contract(inline, settings);
            }

            if (unionType(body.Schema) is { } union)
            {
                return Contract(union, settings);
            }

            // A map root writes no class: the loader registers it as a scalar root, so the body is
            // typed from its value schema the way the same map at a property already is.
            if (typer.Dictionary(body.Schema, name => Contract(name, settings)) is { } mapped)
            {
                return mapped;
            }

            // Every other component root that writes no class — a scalar, an enum, a boolean or an
            // array — is typed by its shape, as the same reference at a property already is. A
            // binary payload keeps JsonElement: its bytes are not the string the schema says.
            if (body.Kind == BodyKind.Json &&
                !SchemaTypes.IsBinary(typer.Dereference(body.Schema)))
            {
                var shape = typer.Map(body.Schema, name => Contract(name, settings));
                if (shape.Name != "JsonElement")
                {
                    return shape.Name;
                }
            }
        }

        return "JsonElement";
    }

    /// <summary>
    /// The class an array's items are typed as: the model the loader registered for an inline
    /// object at the position, the model an item references, or the base a union of that
    /// hierarchy's subtypes names. <see langword="null"/> when none holds.
    /// </summary>
    private static string? ArrayElement(
        JsonElement items,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        string? inline = null) =>
        inline ?? (SchemaTypes.Reference(items) is { } reference
            ? typeName(reference)
            : unionType(items));

    /// <summary>
    /// The parts a multipart schema names, in document order. A schema that resolves to an object
    /// with a <c>properties</c> map names one part per property — a <c>format: binary</c> property
    /// as a file part, a scalar as a text field, and anything else as a JSON part. An array is one
    /// part per entry — a scalar as text, a model or another named type as JSON — or one part
    /// holding the entries comma-joined when the part's <c>encoding</c> turns <c>explode</c> off,
    /// and the encoding's <c>contentType</c> is the media type the part is written under. A schema
    /// that names no property keeps the single <c>files[0]</c> file part, because nothing in the
    /// document says what else to send; an empty map names no part at all.
    /// </summary>
    private static List<MultipartPart> ReadParts(
        BodyInfo body,
        SchemaTyper typer,
        CodeGenSettings settings,
        HashSet<string> used)
    {
        var target = typer.Dereference(body.Schema);
        if (target.ValueKind != JsonValueKind.Object ||
            !target.TryGetProperty("properties", out var properties) ||
            properties.ValueKind != JsonValueKind.Object)
        {
            return
            [
                new MultipartPart
                {
                    Name = FallbackPartName,
                    Parameter = Unique("file", used),
                    FileNameParameter = Unique("fileName", used),
                    Kind = MultipartPartKind.File,
                    Type = "Stream",
                    Required = true,
                },
            ];
        }

        var required = RequiredParts(target);
        var fields = properties
            .EnumerateObject()
            .Select(part => (Name: part.Name, Schema: part.Value, Resolved: typer.Dereference(part.Value)))
            .ToList();
        // A body with one file keeps the file/fileName pair every generated upload had, so a
        // document that names its part something else does not rename the caller's arguments.
        var singleFile = fields.Count(field => SchemaTypes.IsBinary(field.Resolved)) == 1;

        var parts = new List<MultipartPart>();
        foreach (var (name, partSchema, resolved) in fields)
        {
            var encoding = PartEncoding(body.Encoding, name);
            var mediaType = PartMediaType(encoding);
            if (SchemaTypes.IsBinary(resolved))
            {
                // A file part is always required: the document names a part the request carries,
                // and a caller cannot send a stream it never supplied.
                var parameter = Unique(singleFile ? "file" : Naming.Camel(name), used);
                parts.Add(new MultipartPart
                {
                    Name = name,
                    Parameter = parameter,
                    FileNameParameter = Unique(
                        singleFile ? "fileName" : parameter.TrimStart('@') + "FileName",
                        used),
                    Kind = MultipartPartKind.File,
                    MediaType = mediaType,
                    Type = "Stream",
                    Required = true,
                });
                continue;
            }

            // An array of models is one part per entry only when the part explodes; the form
            // serialization has no comma-joined form for anything but a scalar, so a part that
            // turns explode off sends the array as one JSON part.
            if (ArrayElementOf(resolved, typer, settings) is { } element)
            {
                parts.Add(new MultipartPart
                {
                    Name = name,
                    Parameter = Unique(Naming.Camel(name), used),
                    Kind = MultipartPartKind.Many,
                    ItemKind = element.Kind,
                    Type = $"IReadOnlyList<{element.Type}>",
                    MediaType = mediaType,
                    Explode = Explodes(encoding),
                    Required = required.Contains(name),
                });
                continue;
            }

            var mapped = typer.Map(partSchema, model => Contract(model, settings));
            parts.Add(new MultipartPart
            {
                Name = name,
                Parameter = Unique(Naming.Camel(name), used),
                Kind = ScalarKind(mapped.Name) ?? MultipartPartKind.Json,
                Type = mapped.Name,
                MediaType = mediaType,
                Required = required.Contains(name),
            });
        }

        return parts;
    }

    /// <summary>
    /// The part name a <c>multipart/form-data</c> body falls back to when its schema names no
    /// property: the one part the YouTrack attachment upload always carried.
    /// </summary>
    private const string FallbackPartName = "files[0]";

    /// <summary>
    /// The encoding entry a part's name carries, or <see langword="null"/> when the media type says
    /// nothing about the part.
    /// </summary>
    private static JsonElement? PartEncoding(JsonElement encoding, string name) =>
        encoding.ValueKind == JsonValueKind.Object &&
            encoding.TryGetProperty(name, out var entry) &&
            entry.ValueKind == JsonValueKind.Object
                ? entry
                : null;

    /// <summary>
    /// The media type a part's encoding declares, or <see langword="null"/> when it names none or
    /// names a wildcard no single part can carry.
    /// </summary>
    private static string? PartMediaType(JsonElement? encoding) =>
        EncodingText(encoding, "contentType") is { } declared &&
            !declared.Contains('*', StringComparison.Ordinal)
                ? MediaTypes.Bare(declared)
                : null;

    /// <summary>
    /// True unless the part's encoding turns <c>explode</c> off. The form serialization explodes by
    /// default, so a part that names no encoding sends one part per entry.
    /// </summary>
    private static bool Explodes(JsonElement? encoding) =>
        encoding is not { } entry ||
            !entry.TryGetProperty("explode", out var explode) ||
            explode.ValueKind != JsonValueKind.False;

    private static string? EncodingText(JsonElement? encoding, string keyword) =>
        encoding is { } entry &&
            entry.TryGetProperty(keyword, out var value) &&
            value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

    /// <summary>
    /// How an array part's entries travel, or <see langword="null"/> when they cannot be sent as
    /// parts of their own. A scalar entry is a text field; any other entry the run can name — a
    /// model, an array, a map — is a JSON part. A file entry needs a name of its own per part, and
    /// an entry typed as raw JSON keeps the one part the whole array is written as.
    /// </summary>
    private static (MultipartPartKind Kind, string Type)? ArrayElementOf(
        JsonElement schema,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        if (SchemaTypes.Name(schema) != "array" ||
            !schema.TryGetProperty("items", out var items))
        {
            return null;
        }

        if (SchemaTypes.IsBinary(typer.Dereference(items)))
        {
            return null;
        }

        var element = typer.Map(items, model => Contract(model, settings));
        if (element.AlwaysNullable)
        {
            return null;
        }

        return (ScalarKind(element.Name) ?? MultipartPartKind.Json, element.Name);
    }

    /// <summary>How a scalar type travels as a part, or <see langword="null"/> when it is not one.</summary>
    private static MultipartPartKind? ScalarKind(string type) => type switch
    {
        "string" => MultipartPartKind.Text,
        "int" or "long" or "double" => MultipartPartKind.Number,
        "bool" => MultipartPartKind.Boolean,
        _ => null,
    };

    /// <summary>The names a multipart schema's <c>required</c> list holds.</summary>
    private static HashSet<string> RequiredParts(JsonElement schema) =>
        schema.TryGetProperty("required", out var required) &&
        required.ValueKind == JsonValueKind.Array
            ? required
                .EnumerateArray()
                .Where(static item => item.ValueKind == JsonValueKind.String)
                .Select(static item => item.GetString()!)
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// The parameters one part adds: a stream and its file name for a file part, and the typed
    /// value for every other. An optional part carries a <c>?</c> and a <c>null</c> default, so
    /// the emitter can leave it out of the form.
    /// </summary>
    private static IEnumerable<string> PartLines(MultipartPart part)
    {
        var optional = part.Required ? string.Empty : "?";
        var fallback = part.Required ? string.Empty : " = null";
        if (part.Kind == MultipartPartKind.File)
        {
            // A file part is always required, so neither argument carries a default.
            yield return $"Stream {part.Parameter}";
            yield return $"string {part.FileNameParameter}";
            yield break;
        }

        yield return $"{part.Type}{optional} {part.Parameter}{fallback}";
    }

    private static void WritePartDocumentation(CodeWriter writer, MultipartPart part)
    {
        var name = Naming.Xml(part.Name);
        var parameter = part.Parameter.TrimStart('@');
        if (part.Kind == MultipartPartKind.File)
        {
            writer.Line($"/// <param name=\"{parameter}\">Content of the <c>{name}</c> part.</param>");
            writer.Line($"/// <param name=\"{part.FileNameParameter!.TrimStart('@')}\">File name sent with the <c>{name}</c> part.</param>");
            return;
        }

        if (part.Kind == MultipartPartKind.Many)
        {
            writer.Line((part.Explode, part.ItemKind) switch
            {
                (true, _) => $"/// <param name=\"{parameter}\">The <c>{name}</c> parts, one per entry.</param>",
                (false, MultipartPartKind.Json) =>
                    $"/// <param name=\"{parameter}\">The <c>{name}</c> part, the array as one JSON value.</param>",
                _ => $"/// <param name=\"{parameter}\">The <c>{name}</c> part, its entries comma-joined.</param>",
            });
            return;
        }

        writer.Line($"/// <param name=\"{parameter}\">The <c>{name}</c> part.</param>");
    }

    /// <summary>
    /// The signature of the selected response. A response that declares a non-empty
    /// <c>headers</c> map is wrapped in an <c>ApiResponse</c> envelope, because a bare return type
    /// has nowhere to put a header; a response with headers and no body is no longer void for the
    /// same reason.
    /// </summary>
    private static ResponseTypeInfo ResponseType(
        ResponseInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        var body = BodyType(response, typeName, unionType, typer, settings);
        if (!response.HasHeaders)
        {
            return body;
        }

        var signature = body.Kind switch
        {
            ResponseKind.Void => "Task<ApiResponse>",
            ResponseKind.Array => $"Task<ApiResponse<IReadOnlyList<{body.Element}>>>",
            _ => $"Task<ApiResponse<{body.Element}>>",
        };
        return body with { HasHeaders = true, Signature = signature };
    }

    private static ResponseTypeInfo BodyType(
        ResponseInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        switch (MediaTypes.KindOf(response.ContentType, response.Schema ?? default))
        {
            case BodyKind.Binary:
                return new ResponseTypeInfo(ResponseKind.Binary, "byte[]", "Task<byte[]>");
            case BodyKind.Text or BodyKind.Form or BodyKind.Multipart or BodyKind.Other:
                return new ResponseTypeInfo(ResponseKind.Text, "string", "Task<string>");
        }

        var schema = response.Schema;
        if (schema is null)
        {
            // A selected JSON representation without a schema still declares a body, so it is
            // carried as JsonElement; only a response that selected nothing is void.
            return response.HasContent
                ? new ResponseTypeInfo(ResponseKind.Single, "JsonElement", "Task<JsonElement>")
                : new ResponseTypeInfo(ResponseKind.Void, string.Empty, "Task");
        }

        if (schema.Value.ValueKind != JsonValueKind.Object)
        {
            return new ResponseTypeInfo(ResponseKind.Single, "JsonElement", "Task<JsonElement>");
        }

        if (SchemaTypes.Reference(schema.Value) is { } reference &&
            typeName(reference) is { } referenced)
        {
            return new ResponseTypeInfo(ResponseKind.Single, Contract(referenced, settings), $"Task<{Contract(referenced, settings)}>");
        }

        if (unionType(schema.Value) is { } union)
        {
            return new ResponseTypeInfo(ResponseKind.Single, Contract(union, settings), $"Task<{Contract(union, settings)}>");
        }

        // An inline object response is registered as a model of its own by the loader.
        if (SchemaTypes.Name(schema.Value) == "array")
        {
            var element = schema.Value.TryGetProperty("items", out var items)
                ? ArrayElement(items, typeName, unionType, response.Model) is { } named
                    ? Contract(named, settings)
                    : "JsonElement"
                : "JsonElement";
            return new ResponseTypeInfo(ResponseKind.Array, element, $"Task<IReadOnlyList<{element}>>");
        }

        if (response.Model is { } inline)
        {
            return new ResponseTypeInfo(ResponseKind.Single, Contract(inline, settings), $"Task<{Contract(inline, settings)}>");
        }

        // A map root writes no class, so the response is typed from its value schema.
        if (typer.Dictionary(schema.Value, name => Contract(name, settings)) is { } mapped)
        {
            return new ResponseTypeInfo(ResponseKind.Single, mapped, $"Task<{mapped}>");
        }

        // A scalar, enum, boolean or array root writes no class either; the reference is typed by
        // the shape it names, as the same reference at a property already is.
        var shape = SchemaTypes.Reference(schema.Value) is not null &&
            !SchemaTypes.IsBinary(typer.Dereference(schema.Value))
            ? typer.Map(schema.Value, name => Contract(name, settings))
            : new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
        if (shape.Name != "JsonElement")
        {
            if (shape.Name.StartsWith("List<", StringComparison.Ordinal) &&
                shape.Name.EndsWith('>'))
            {
                var element = shape.Name["List<".Length..^1];
                return new ResponseTypeInfo(ResponseKind.Array, element, $"Task<IReadOnlyList<{element}>>");
            }

            return new ResponseTypeInfo(ResponseKind.Single, shape.Name, $"Task<{shape.Name}>");
        }

        return new ResponseTypeInfo(ResponseKind.Single, "JsonElement", "Task<JsonElement>");
    }

    /// <summary>The SDK files import the contracts namespace, so a model named after a BCL type
    /// (a Stripe schema called <c>File</c>) would be ambiguous with it. Qualify model references.</summary>
    private static string Contract(string name, CodeGenSettings settings) => settings.Contract(name);

    internal static string SchemaType(JsonElement schema) => SchemaTypes.Name(schema) ?? "string";

    private static string? Format(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("format", out var format) &&
        format.ValueKind == JsonValueKind.String
            ? format.GetString()
            : null;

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