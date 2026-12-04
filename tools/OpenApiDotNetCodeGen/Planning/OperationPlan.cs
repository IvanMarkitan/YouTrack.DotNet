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
        string? fileParameter,
        string? fileNameParameter,
        string? filePartName,
        string cancellationToken,
        ResponseTypeInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        Operation = operation;
        MethodName = methodName;
        PathParameters = pathParameters;
        QueryParameters = queryParameters;
        HeaderParameters = headerParameters;
        CookieParameters = cookieParameters;
        QueryString = queryString;
        BodyName = bodyName;
        FileParameter = fileParameter;
        FileNameParameter = fileNameParameter;
        FilePartName = filePartName;
        CancellationToken = cancellationToken;
        Response = response;
        _typeName = typeName;
        _unionType = unionType;
        _typer = typer;
        _settings = settings;
    }

    private readonly Func<string, string?> _typeName;
    private readonly Func<JsonElement, string?> _unionType;
    private readonly SchemaTyper _typer;
    private readonly CodeGenSettings _settings;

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

    public string? FileParameter { get; }

    public string? FileNameParameter { get; }

    /// <summary>
    /// The name the single multipart part is written under: the binary property's name when the
    /// schema declares exactly one, and <c>files[0]</c> otherwise. A part the schema does not name
    /// cannot be guessed, so the fallback keeps the request valid and lint reports the loss.
    /// </summary>
    public string? FilePartName { get; }

    public string CancellationToken { get; }

    public ResponseTypeInfo Response { get; }

    public static OperationPlan Create(
        OperationInfo operation,
        string methodName,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings? settings = null)
    {
        settings ??= CodeGenSettings.Default;
        var pathParameters = new List<(ParameterInfo Parameter, string Name)>();
        var queryParameters = new List<(ParameterInfo Parameter, string Name)>();
        // The emitter declares these locals, so a parameter may not take the same name.
        var used = new HashSet<string>(StringComparer.Ordinal)
        {
            "queryParameters", "url", "request", "form", "result", "entry", "cookies",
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

        string? fileParameter = null;
        string? fileNameParameter = null;
        string? filePartName = null;
        if (operation.Body is { IsMultipart: true } multipart)
        {
            fileParameter = Unique("file", used);
            fileNameParameter = Unique("fileName", used);
            filePartName = MultipartPartName(multipart.Schema);
        }

        return new OperationPlan(
            operation,
            methodName,
            pathParameters,
            queryParameters,
            headerParameters,
            cookieParameters,
            queryString,
            bodyName,
            fileParameter,
            fileNameParameter,
            filePartName,
            Unique("cancellationToken", used),
            ResponseType(operation.Response, typeName, unionType, typer, settings),
            typeName,
            unionType,
            typer,
            settings);
    }

    public void WriteDocumentation(CodeWriter writer)
    {
        var summary = string.IsNullOrWhiteSpace(Operation.Summary)
            ? $"Sends {Operation.Verb.ToUpperInvariant()} {Operation.Path}."
            : Operation.Summary;
        writer.Line($"/// <summary>{Naming.Summary(summary)}</summary>");

        foreach (var (parameter, name) in PathParameters)
        {
            writer.Line($"/// <param name=\"{name.TrimStart('@')}\">{Describe(parameter, "path")}</param>");
        }

        if (Operation.Body is { IsMultipart: true })
        {
            writer.Line($"/// <param name=\"{FileParameter}\">Content of the attachment to upload.</param>");
            writer.Line($"/// <param name=\"{FileNameParameter}\">File name sent with the attachment.</param>");
        }
        else if (BodyName is not null)
        {
            writer.Line($"/// <param name=\"{BodyName}\">The request body.</param>");
        }

        foreach (var (parameter, name) in QueryParameters)
        {
            writer.Line($"/// <param name=\"{name.TrimStart('@')}\">{Describe(parameter, "query")}</param>");
        }

        foreach (var (parameter, name) in HeaderParameters)
        {
            writer.Line($"/// <param name=\"{name.TrimStart('@')}\">{Describe(parameter, "header")}</param>");
        }

        foreach (var (parameter, name) in CookieParameters)
        {
            writer.Line($"/// <param name=\"{name.TrimStart('@')}\">{Describe(parameter, "cookie")}</param>");
        }

        if (QueryString is { } queryString)
        {
            writer.Line(
                $"/// <param name=\"{queryString.Name.TrimStart('@')}\">" +
                $"{Describe(queryString.Parameter, "query string")}</param>");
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

    private static string Describe(ParameterInfo parameter, string kind) =>
        string.IsNullOrWhiteSpace(parameter.Description)
            ? $"The <c>{Naming.Xml(parameter.Name)}</c> {kind} parameter."
            : Naming.Summary(parameter.Description);

    public List<string> ParameterLines()
    {
        var signature = new List<string>();
        signature.AddRange(PathParameters.Select(static item => $"string {item.Name}"));

        if (Operation.Body is { IsMultipart: true })
        {
            signature.Add($"Stream {FileParameter}");
            signature.Add($"string {FileNameParameter}");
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
            if (segment.Length > 2 && segment[0] == '{' && segment[^1] == '}')
            {
                builder.Append("By").Append(Naming.Pascal(segment[1..^1]));
            }
            else
            {
                builder.Append(Naming.Pascal(segment));
            }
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

        var defaultValue = kind == QueryKind.String ? StringDefault(parameter.Schema) : "null";
        return $"{type} {name} = {defaultValue}";
    }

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

    private static string StringDefault(JsonElement schema)
    {
        if (schema.ValueKind == JsonValueKind.Object &&
            schema.TryGetProperty("default", out var value) &&
            value.ValueKind == JsonValueKind.String &&
            value.GetString() is { } text)
        {
            return $"\"{Naming.Literal(text)}\"";
        }

        return "null";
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
            if (body.Model is { } inline)
            {
                return Contract(inline, settings);
            }

            if (unionType(body.Schema) is { } union)
            {
                return Contract(union, settings);
            }

            if (body.Kind == BodyKind.Json &&
                SchemaTypes.Name(body.Schema) == "array" &&
                body.Schema.TryGetProperty("items", out var items))
            {
                if (ArrayElement(items, typeName, unionType) is { } element)
                {
                    return $"List<{Contract(element, settings)}>";
                }
            }

            // A map root writes no class: the loader registers it as a scalar root, so the body is
            // typed from its value schema the way the same map at a property already is.
            if (typer.Dictionary(body.Schema, name => Contract(name, settings)) is { } mapped)
            {
                return mapped;
            }
        }

        return "JsonElement";
    }

    /// <summary>
    /// The class an array's items are typed as: the model an item references, or the base a union
    /// of that hierarchy's subtypes names. <see langword="null"/> when neither holds.
    /// </summary>
    private static string? ArrayElement(
        JsonElement items,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType) =>
        SchemaTypes.Reference(items) is { } reference
            ? typeName(reference)
            : unionType(items);

    /// <summary>
    /// The name a multipart body's one part is written under. A schema describing exactly one
    /// <c>format: binary</c> property names it, and <c>files[0]</c> stands in for every other
    /// shape — a schema with several parts, a part that is not binary, no schema at all, or one
    /// written as a reference the loader does not follow here.
    /// </summary>
    private static string MultipartPartName(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("properties", out var properties) ||
            properties.ValueKind != JsonValueKind.Object)
        {
            return FallbackPartName;
        }

        var names = properties.EnumerateObject().ToList();
        return names.Count == 1 && SchemaTypes.IsBinary(names[0].Value)
            ? names[0].Name
            : FallbackPartName;
    }

    private const string FallbackPartName = "files[0]";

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
        if (response.Model is { } inline)
        {
            return new ResponseTypeInfo(ResponseKind.Single, Contract(inline, settings), $"Task<{Contract(inline, settings)}>");
        }

        if (SchemaTypes.Name(schema.Value) == "array")
        {
            var element = schema.Value.TryGetProperty("items", out var items)
                ? ArrayElement(items, typeName, unionType) is { } named
                    ? Contract(named, settings)
                    : "JsonElement"
                : "JsonElement";
            return new ResponseTypeInfo(ResponseKind.Array, element, $"Task<IReadOnlyList<{element}>>");
        }

        // A map root writes no class, so the response is typed from its value schema.
        if (typer.Dictionary(schema.Value, name => Contract(name, settings)) is { } mapped)
        {
            return new ResponseTypeInfo(ResponseKind.Single, mapped, $"Task<{mapped}>");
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