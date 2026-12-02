using System.Globalization;
using System.Text;
using System.Text.Json;

namespace YouTrack.DotNet.Generator;

internal enum ResponseKind
{
    Void,
    Single,
    Array,
}

internal readonly record struct ResponseTypeInfo(ResponseKind Kind, string Element, string Signature);

/// <summary>
/// Everything needed to emit one operation, shared by the client partial class and the
/// <c>IYouTrackApi</c> interface so both always describe the same signature.
/// </summary>
internal sealed class OperationPlan
{
    private OperationPlan(
        OperationInfo operation,
        string methodName,
        List<(ParameterInfo Parameter, string Name)> pathParameters,
        List<(ParameterInfo Parameter, string Name)> queryParameters,
        string? bodyName,
        string? fileParameter,
        string? fileNameParameter,
        string cancellationToken,
        ResponseTypeInfo response,
        Func<string, string?> typeName)
    {
        Operation = operation;
        MethodName = methodName;
        PathParameters = pathParameters;
        QueryParameters = queryParameters;
        BodyName = bodyName;
        FileParameter = fileParameter;
        FileNameParameter = fileNameParameter;
        CancellationToken = cancellationToken;
        Response = response;
        _typeName = typeName;
    }

    private readonly Func<string, string?> _typeName;

    public OperationInfo Operation { get; }

    public string MethodName { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> PathParameters { get; }

    public IReadOnlyList<(ParameterInfo Parameter, string Name)> QueryParameters { get; }

    public string? BodyName { get; }

    public string? FileParameter { get; }

    public string? FileNameParameter { get; }

    public string CancellationToken { get; }

    public ResponseTypeInfo Response { get; }

    public static OperationPlan Create(
        OperationInfo operation,
        string methodName,
        Func<string, string?> typeName)
    {
        var pathParameters = new List<(ParameterInfo Parameter, string Name)>();
        var queryParameters = new List<(ParameterInfo Parameter, string Name)>();
        // The emitter declares these locals, so a parameter may not take the same name.
        var used = new HashSet<string>(StringComparer.Ordinal)
        {
            "queryParameters", "url", "request", "form", "result", "entry",
        };

        foreach (var parameter in operation.PathParameters)
        {
            pathParameters.Add((parameter, Unique(Naming.Camel(parameter.Name), used)));
        }

        foreach (var parameter in operation.QueryParameters)
        {
            queryParameters.Add((parameter, Unique(Naming.Camel(parameter.Name), used)));
        }

        string? bodyName = null;
        if (operation.Body is { IsMultipart: false })
        {
            bodyName = Unique("body", used);
        }

        string? fileParameter = null;
        string? fileNameParameter = null;
        if (operation.Body is { IsMultipart: true })
        {
            fileParameter = Unique("file", used);
            fileNameParameter = Unique("fileName", used);
        }

        return new OperationPlan(
            operation,
            methodName,
            pathParameters,
            queryParameters,
            bodyName,
            fileParameter,
            fileNameParameter,
            Unique("cancellationToken", used),
            ResponseType(operation.Response, typeName),
            typeName);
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

        writer.Line($"/// <param name=\"{CancellationToken}\">The token that cancels the request.</param>");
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
        else if (Operation.Body is not null)
        {
            signature.Add($"{RequestBodyType(Operation.Body, _typeName)} {BodyName}");
        }

        signature.AddRange(QueryParameters.Select(item => QueryParameter(item.Parameter, item.Name)));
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
            _ => "Send",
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

    private static string QueryParameter(ParameterInfo parameter, string name)
    {
        var kind = QueryKindOf(parameter.Schema);
        var type = kind switch
        {
            QueryKind.Boolean => "bool?",
            QueryKind.Integer => "int?",
            QueryKind.Long => "long?",
            QueryKind.StringArray => "IReadOnlyList<string>?",
            QueryKind.BooleanArray => "IReadOnlyList<bool>?",
            QueryKind.IntegerArray => "IReadOnlyList<int>?",
            QueryKind.LongArray => "IReadOnlyList<long>?",
            _ => "string?",
        };

        var defaultValue = kind == QueryKind.String ? StringDefault(parameter.Schema) : "null";
        return $"{type} {name} = {defaultValue}";
    }

    private static string StringDefault(JsonElement schema)
    {
        if (schema.ValueKind == JsonValueKind.Object &&
            schema.TryGetProperty("default", out var value) &&
            value.ValueKind == JsonValueKind.String &&
            value.GetString() is { Length: > 0 } text)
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
    }

    internal static QueryKind QueryKindOf(JsonElement schema)
    {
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

    private static string RequestBodyType(BodyInfo body, Func<string, string?> typeName)
    {
        if (body.Schema.ValueKind == JsonValueKind.Object)
        {
            if (body.Schema.TryGetProperty("$ref", out var reference) &&
                reference.ValueKind == JsonValueKind.String &&
                typeName(reference.GetString()!) is { } named)
            {
                return Contract(named);
            }

            if (SchemaTypes.Name(body.Schema) == "array" &&
                body.Schema.TryGetProperty("items", out var items) &&
                items.ValueKind == JsonValueKind.Object &&
                items.TryGetProperty("$ref", out var itemReference) &&
                itemReference.ValueKind == JsonValueKind.String &&
                typeName(itemReference.GetString()!) is { } element)
            {
                return $"List<{Contract(element)}>";
            }
        }

        return "JsonElement";
    }

    private static ResponseTypeInfo ResponseType(
        ResponseInfo response,
        Func<string, string?> typeName)
    {
        var schema = response.Schema;
        if (schema is null || schema.Value.ValueKind != JsonValueKind.Object)
        {
            return new ResponseTypeInfo(ResponseKind.Void, string.Empty, "Task");
        }

        if (schema.Value.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String)
        {
            return typeName(reference.GetString()!) is { } named
                ? new ResponseTypeInfo(ResponseKind.Single, Contract(named), $"Task<{Contract(named)}>")
                : new ResponseTypeInfo(ResponseKind.Single, "JsonElement", "Task<JsonElement>");
        }

        if (SchemaTypes.Name(schema.Value) == "array")
        {
            var named = schema.Value.TryGetProperty("items", out var items) &&
                items.ValueKind == JsonValueKind.Object &&
                items.TryGetProperty("$ref", out var itemReference) &&
                itemReference.ValueKind == JsonValueKind.String
                ? typeName(itemReference.GetString()!)
                : null;
            var element = named is null ? "JsonElement" : Contract(named);
            return new ResponseTypeInfo(ResponseKind.Array, element, $"Task<IReadOnlyList<{element}>>");
        }

        return new ResponseTypeInfo(ResponseKind.Single, "JsonElement", "Task<JsonElement>");
    }

    /// <summary>The SDK files import the contracts namespace, so a model named after a BCL type
    /// (a Stripe schema called <c>File</c>) would be ambiguous with it. Qualify model references.</summary>
    private static string Contract(string name) => "global::YouTrack.DotNet.Contracts." + name;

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

/// <summary>Assigns the globally unique method name each operation gets on the client.</summary>
internal static class MethodNamer
{
    public static Dictionary<OperationInfo, string> Assign(IEnumerable<OperationInfo> operations)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new Dictionary<OperationInfo, string>();

        foreach (var operation in operations)
        {
            var method = OperationPlan.BuildMethodName(operation);
            if (!counts.TryGetValue(method, out var count))
            {
                counts[method] = 1;
                names[operation] = method;
            }
            else
            {
                counts[method] = ++count;
                names[operation] = method + count.ToString(CultureInfo.InvariantCulture);
            }
        }

        return names;
    }
}