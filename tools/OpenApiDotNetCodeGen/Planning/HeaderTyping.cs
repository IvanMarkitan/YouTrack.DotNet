using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>How a response header's value is carried and read.</summary>
internal enum HeaderKind
{
    String,
    Boolean,
    Integer,
    Long,
    Number,
    StringArray,
    BooleanArray,
    IntegerArray,
    LongArray,
    NumberArray,
    Json,
    JsonArray,
}

/// <summary>
/// The C# type a response header is carried as and the expression that reads it off the envelope's
/// wire map. A header has no style of its own: the specification sends a header that carries an array
/// as one comma-separated value, which is what a plain value is split on. A header declared with
/// <c>content</c> under a JSON media type carries one JSON value, so its text is read as JSON.
/// </summary>
internal static class HeaderTyping
{
    /// <summary>
    /// The kind a header's schema types it as. A reference the loader could not follow names no
    /// shape to read, so the value stays the text the server sent.
    /// </summary>
    public static HeaderKind KindOf(HeaderInfo header)
    {
        var schema = header.Schema;
        if (SchemaTypes.Reference(schema) is not null)
        {
            return header.Serialized ? HeaderKind.Json : HeaderKind.String;
        }

        if (SchemaTypes.Name(schema) == "array")
        {
            var items = schema.ValueKind == JsonValueKind.Object &&
                schema.TryGetProperty("items", out var element)
                ? element
                : default;
            return SchemaTypes.Name(items) switch
            {
                "boolean" => HeaderKind.BooleanArray,
                "integer" => Format(items) == "int64" ? HeaderKind.LongArray : HeaderKind.IntegerArray,
                "number" => HeaderKind.NumberArray,
                "string" => HeaderKind.StringArray,
                _ => header.Serialized ? HeaderKind.JsonArray : HeaderKind.StringArray,
            };
        }

        return SchemaTypes.Name(schema) switch
        {
            "boolean" => HeaderKind.Boolean,
            "integer" => Format(schema) == "int64" ? HeaderKind.Long : HeaderKind.Integer,
            "number" => HeaderKind.Number,
            "string" => HeaderKind.String,
            _ => header.Serialized ? HeaderKind.Json : HeaderKind.String,
        };
    }

    /// <summary>The C# type the header's member is declared as.</summary>
    public static string Type(HeaderKind kind) => kind switch
    {
        HeaderKind.Boolean => "bool",
        HeaderKind.Integer => "int",
        HeaderKind.Long => "long",
        HeaderKind.Number => "double",
        HeaderKind.StringArray => "IReadOnlyList<string>",
        HeaderKind.BooleanArray => "IReadOnlyList<bool>",
        HeaderKind.IntegerArray => "IReadOnlyList<int>",
        HeaderKind.LongArray => "IReadOnlyList<long>",
        HeaderKind.NumberArray => "IReadOnlyList<double>",
        HeaderKind.Json => "JsonElement",
        HeaderKind.JsonArray => "IReadOnlyList<JsonElement>",
        _ => "string",
    };

    /// <summary>
    /// True when the header's member is always set: the document says the server sends it and its
    /// schema forbids null. Every other header is read only when the server sent it.
    /// </summary>
    public static bool Required(HeaderInfo header) =>
        header.Required && !SchemaTypes.Nullable(header.Schema);

    /// <summary>
    /// The expression the header's member is read with. An optional header is looked up first, so a
    /// server that omits it leaves the member null instead of failing the read; a required one is read
    /// straight from the map, because the document says the server always sends it.
    /// </summary>
    /// <param name="local">The name the wire text is held in, which the caller keeps unique.</param>
    public static string Initializer(HeaderInfo header, string local)
    {
        var kind = KindOf(header);
        var literal = Naming.Literal(header.Name);
        if (Required(header))
        {
            return Value(header, kind, $"headers[\"{literal}\"]");
        }

        return $"headers.TryGetValue(\"{literal}\", out var {local}) ? {Value(header, kind, local)} : null";
    }

    private static string Value(HeaderInfo header, HeaderKind kind, string text) =>
        header.Serialized ? Deserialized(kind, text) : Parsed(kind, text);

    /// <summary>
    /// A plain header value: a scalar the wire spells as text, or a comma-separated list.
    /// </summary>
    private static string Parsed(HeaderKind kind, string text) => kind switch
    {
        HeaderKind.Boolean => $"bool.Parse({text})",
        HeaderKind.Integer => $"int.Parse({text}, CultureInfo.InvariantCulture)",
        HeaderKind.Long => $"long.Parse({text}, CultureInfo.InvariantCulture)",
        HeaderKind.Number => $"double.Parse({text}, CultureInfo.InvariantCulture)",
        HeaderKind.StringArray => $"{text}.Split(',')",
        HeaderKind.BooleanArray =>
            $"{text}.Split(',').Select(static part => bool.Parse(part.Trim())).ToList()",
        HeaderKind.IntegerArray =>
            $"{text}.Split(',').Select(static part => int.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToList()",
        HeaderKind.LongArray =>
            $"{text}.Split(',').Select(static part => long.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToList()",
        HeaderKind.NumberArray =>
            $"{text}.Split(',').Select(static part => double.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToList()",
        HeaderKind.Json => $"JsonSerializer.Deserialize<JsonElement>({text})",
        HeaderKind.JsonArray =>
            $"JsonSerializer.Deserialize<JsonElement[]>({text}) ?? Array.Empty<JsonElement>()",
        _ => text,
    };

    /// <summary>
    /// A header that carries one serialized JSON value: the whole text is read as the schema's type,
    /// so an array arrives as one array rather than a comma-separated list.
    /// </summary>
    private static string Deserialized(HeaderKind kind, string text) => kind switch
    {
        HeaderKind.String => $"JsonSerializer.Deserialize<string>({text})!",
        HeaderKind.Boolean => $"JsonSerializer.Deserialize<bool>({text})",
        HeaderKind.Integer => $"JsonSerializer.Deserialize<int>({text})",
        HeaderKind.Long => $"JsonSerializer.Deserialize<long>({text})",
        HeaderKind.Number => $"JsonSerializer.Deserialize<double>({text})",
        HeaderKind.StringArray => $"JsonSerializer.Deserialize<string[]>({text}) ?? Array.Empty<string>()",
        HeaderKind.BooleanArray => $"JsonSerializer.Deserialize<bool[]>({text}) ?? Array.Empty<bool>()",
        HeaderKind.IntegerArray => $"JsonSerializer.Deserialize<int[]>({text}) ?? Array.Empty<int>()",
        HeaderKind.LongArray => $"JsonSerializer.Deserialize<long[]>({text}) ?? Array.Empty<long>()",
        HeaderKind.NumberArray => $"JsonSerializer.Deserialize<double[]>({text}) ?? Array.Empty<double>()",
        _ => $"JsonSerializer.Deserialize<JsonElement>({text})",
    };

    private static string? Format(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("format", out var format) &&
        format.ValueKind == JsonValueKind.String
            ? format.GetString()
            : null;
}