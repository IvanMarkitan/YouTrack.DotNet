using System.Globalization;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The kind a query parameter is carried as and the default its signature holds, read from
/// the document's schema alone so planning and emission ask the same question the same way.
/// </summary>
internal static class QueryTyping
{
    /// <summary>
    /// The kind a parameter is carried as. The <c>deepObject</c> style is the one query style that
    /// expands into a pair per member, and a header's <c>simple</c> style is the one header style
    /// whose object form <c>explode</c> changes, so both are answered before the schema decides
    /// the type.
    /// </summary>
    internal static QueryKind KindOf(ParameterInfo parameter) =>
        parameter.In == "query" && parameter.Style == "deepObject"
            ? QueryKind.DeepObject
            : parameter.In == "header" && SchemaType(parameter.Schema) == "object"
                ? QueryKind.HeaderObject
                : KindOf(parameter.Schema);

    /// <summary>
    /// The C# type a query, header or cookie parameter is carried as, written nullable because the
    /// caller may leave it out; a required parameter drops the <c>?</c> unless the document allows a
    /// null value.
    /// </summary>
    internal static string Type(QueryKind kind) => kind switch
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
        QueryKind.HeaderObject => "IReadOnlyDictionary<string, string?>?",
        _ => "string?",
    };

    internal static QueryKind KindOf(JsonElement schema)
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

    /// <summary>
    /// The C# default an optional parameter carries: the document's scalar default as the constant
    /// the signature can hold, or <c>null</c> when the document names none or names one the
    /// parameter's type cannot express — an object, an array, or an integer out of range.
    /// </summary>
    internal static string Default(ParameterInfo parameter, QueryKind kind) =>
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

    internal static string SchemaType(JsonElement schema) => SchemaTypes.Name(schema) ?? "string";

    private static string? Format(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("format", out var format) &&
        format.ValueKind == JsonValueKind.String
            ? format.GetString()
            : null;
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

        /// <summary>
        /// A <c>simple</c> header parameter whose schema is an object: the caller supplies one
        /// string per member, and the emitter writes the pair form the header's <c>explode</c>
        /// decides — <c>key=value</c> pairs when exploded, key and value alternating when not.
        /// </summary>
        HeaderObject,

        /// <summary>A reference that names no component schema, carried as <c>JsonElement</c>.</summary>
        Json,
    }