using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Decides the <see cref="CsType"/> of a schema position. The loader keeps a schema as the JSON the
/// document spelled, so the type of a property, a body or a response is decided here from that shape
/// and the models around it: a reference names a model (or the shape a scalar root holds), an array
/// nests its item, and a map nests the type of its <c>patternProperties</c> values or of its
/// <c>additionalProperties</c>.
/// </summary>
internal sealed class SchemaTyper
{
    private readonly DocumentPlan _plan;

    public SchemaTyper(DocumentPlan plan) => _plan = plan;

    /// <summary>
    /// Types <paramref name="schema"/>. <paramref name="modelName"/> rewrites every model name
    /// the value carries, which an operation signature uses to prefix the contract namespace while
    /// a property leaves the name to the file's imports. <paramref name="inline"/> is the model the
    /// loader registered for an object written at this position — or, for an array, for its
    /// elements — so the value is a class rather than raw JSON. <paramref name="side"/> is the side
    /// of the wire the value is written for, so a model both sides reach is typed as its request
    /// class in a request and as the class the document declares in a response.
    /// </summary>
    public CsType Map(
        JsonElement schema,
        Func<string, string>? modelName = null,
        string? inline = null,
        WireSide? side = null)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return CsType.Raw;
        }

        if (inline is not null)
        {
            var inlineName = Model(Type(inline, side), modelName);
            if (SchemaTypes.Name(schema) != "array")
            {
                return new CsType.Model(inlineName);
            }

            // A `prefixItems` list types each position, so the loader registered a record for the
            // array itself rather than for its elements, and the position is that record.
            if (IsTuple(schema))
            {
                return new CsType.Model(inlineName);
            }

            // An element the document lets be null keeps the `?` the same position carries when
            // it is a scalar or a reference.
            var nullable = schema.TryGetProperty("items", out var element) &&
                SchemaTypes.Nullable(element);
            return new CsType.List(new CsType.Model(inlineName), nullable);
        }

        if (schema.TryGetProperty("$ref", out var reference) &&
            reference.ValueKind == JsonValueKind.String &&
            reference.GetString() is { } target)
        {
            // A root that writes no class still names a type of its own, so the reference reads
            // that name. A root whose values are carried as content keeps its shape: a byte
            // sequence is read as content rather than through a serializer.
            if (_plan.SchemaOf(target) is { Root: SchemaRoot.Scalar } scalar)
            {
                return _plan.ScalarRootType(scalar) is { } root
                    ? new CsType.Model(Model(root, modelName))
                    : Map(scalar.Shape, modelName, side: side);
            }

            return _plan.TypeNameOf(target, side) is { } referenced
                ? new CsType.Model(Model(referenced, modelName))
                : CsType.Raw;
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (part.ValueKind == JsonValueKind.Object &&
                    part.TryGetProperty("$ref", out var composed) &&
                    composed.ValueKind == JsonValueKind.String &&
                    _plan.TypeNameOf(composed.GetString()!, side) is { } composedType)
                {
                    return new CsType.Model(Model(composedType, modelName));
                }
            }

            return CsType.Raw;
        }

        // A union of a discriminated hierarchy's subtypes is carried by that base: the generated
        // converter reads the discriminator and builds the subtype. A union whose members share no
        // such base is carried by the document's union type, whose members name the shape the value
        // holds, so a caller narrows the value instead of reading raw JSON.
        if (SchemaTypes.IsUnion(schema) && _plan.UnionTypeName(schema, side) is { } union)
        {
            return new CsType.Model(Model(union, modelName));
        }

        // A document may leave the type to the keyword, which only an object accepts: a map is
        // named by `patternProperties` or by `additionalProperties` alone, and a pinned value is
        // named by `const`, which can hold one kind of value and no other.
        var type = SchemaTypes.Name(schema) ??
            (MapValues(schema).Count > 0 ? "object" : ConstType(schema));
        switch (type)
        {
            case "array":
                var item = schema.TryGetProperty("items", out var items)
                    ? Map(items, modelName, side: side)
                    : CsType.Raw;
                return new CsType.List(item, item is CsType.RawJson);
            case "object":
                // A map's members are typed by the value schemas the document gives it: one per
                // `patternProperties` pattern, and `additionalProperties` when it names a schema.
                // The map keeps one value type while every one of them types the same; patterns
                // that disagree leave values of no one type, so the map holds raw JSON.
                var values = MapValues(schema);
                if (values.Count > 0)
                {
                    var mapped = values
                        .Select(value => Map(value, modelName, side: side))
                        .ToList();
                    return mapped.All(mapping => mapping.Text == mapped[0].Text)
                        ? new CsType.Map(mapped[0], mapped[0] is CsType.RawJson)
                        : new CsType.Map(CsType.Raw, ValueMayBeNull: false);
                }

                // A free-form object — no fixed member, and no schema saying what its keys hold —
                // is a JSON object whose keys the document never names. A keyword that refuses
                // those keys makes it no map at all, because a map admits exactly what is refused.
                if (HasProperties(schema) || Closed(schema))
                {
                    return CsType.Raw;
                }

                return new CsType.Map(CsType.Raw, ValueMayBeNull: false);
            case "string":
                return new CsType.Scalar(TextKind(schema));
            case "boolean":
                return new CsType.Scalar(CsType.ScalarKind.Bool);
            case "integer":
                var format = schema.TryGetProperty("format", out var formatProperty) ? formatProperty.GetString() : null;
                return new CsType.Scalar(format == "int64" ? CsType.ScalarKind.Long : CsType.ScalarKind.Int);
            case "number":
                return new CsType.Scalar(CsType.ScalarKind.Double);
            default:
                return CsType.Raw;
        }
    }

    /// <summary>
    /// The scalar kind a text position is written as. A <c>base64</c> <c>contentEncoding</c> says
    /// the characters encode bytes, so the member is the bytes themselves; a
    /// <c>contentMediaType</c> naming content a string cannot spell — an image, a PDF, an archive —
    /// makes it a stream; any other text keeps the <c>string</c> the document writes.
    /// </summary>
    private static CsType.ScalarKind TextKind(JsonElement schema)
    {
        if (Keyword(schema, "contentEncoding") is { } encoding &&
            string.Equals(encoding, "base64", StringComparison.OrdinalIgnoreCase))
        {
            return CsType.ScalarKind.Bytes;
        }

        return Keyword(schema, "contentMediaType") is { } mediaType &&
            MediaTypes.KindOf(mediaType) is BodyKind.Binary or BodyKind.Other
                ? CsType.ScalarKind.Stream
                : CsType.ScalarKind.String;
    }

    /// <summary>
    /// True when the schema's text is read as content — a <c>base64</c> encoding, or a media type a
    /// string cannot spell — so the value is bytes rather than a member the serializer carries.
    /// </summary>
    internal static bool CarriesContent(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object &&
        TextKind(schema) is CsType.ScalarKind.Bytes or CsType.ScalarKind.Stream;

    /// <summary>The text a keyword holds, or <see langword="null"/> when it is absent or not a string.</summary>
    private static string? Keyword(JsonElement schema, string keyword) =>
        schema.TryGetProperty(keyword, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// The schema a local reference names, following a chain of references, or the schema itself
    /// when it names none. A <c>$ref</c> that resolves nowhere keeps the reference, so a caller
    /// sees the position as unreadable rather than as an empty schema.
    /// </summary>
    public JsonElement Dereference(JsonElement schema)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (schema.ValueKind == JsonValueKind.Object &&
            SchemaTypes.Reference(schema) is { } reference &&
            seen.Add(reference) &&
            _plan.SchemaOf(reference) is { } target)
        {
            schema = target.Shape;
        }

        return schema;
    }

    /// <summary>
    /// The <c>Dictionary</c> type a map root is written as — a schema carrying
    /// <c>patternProperties</c> or <c>additionalProperties</c> and no model of its own, or a
    /// reference to such a component. <see langword="null"/> for every other position, including a
    /// bare <c>additionalProperties: true</c>, whose values have no shape to name.
    /// </summary>
    public string? Dictionary(JsonElement schema, Func<string, string>? modelName = null, WireSide? side = null) =>
        Map(schema, modelName, side: side) is CsType.Map map ? map.Text : null;

    /// <summary>The class a name is written as on <paramref name="side"/>: the request one for a split model.</summary>
    public string Type(string name, WireSide? side) => _plan.Shapes.Type(name, side);

    /// <summary>
    /// The type a <c>const</c> pins a schema to when the document names no <c>type</c>: a value is
    /// only of the kind it has, so a bare <c>const</c> is the scalar of that kind. A const object,
    /// array or null names no type a member could carry, so it stays raw JSON.
    /// </summary>
    private static string? ConstType(JsonElement schema) =>
        schema.TryGetProperty("const", out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => "string",
                JsonValueKind.True or JsonValueKind.False => "boolean",
                JsonValueKind.Number => value.TryGetInt64(out _) ? "integer" : "number",
                _ => null,
            }
            : null;

    /// <summary>
    /// The value schemas a map's members are typed by: one per <c>patternProperties</c> pattern,
    /// and <c>additionalProperties</c> when it names a schema. A bare <c>true</c> names none, and a
    /// <c>false</c> closes the map to the patterns alone.
    /// </summary>
    private static List<JsonElement> MapValues(JsonElement schema)
    {
        var patterns = schema.TryGetProperty("patternProperties", out var patternProperties) &&
            patternProperties.ValueKind == JsonValueKind.Object
            ? patternProperties.EnumerateObject()
                .Where(static pattern => pattern.Value.ValueKind == JsonValueKind.Object)
                .Select(static pattern => pattern.Value)
                .ToList()
            : [];

        return schema.TryGetProperty("additionalProperties", out var additional) &&
            additional.ValueKind == JsonValueKind.Object
            ? [.. patterns, additional]
            : patterns;
    }

    /// <summary>True when the schema types its array by position rather than by one element type.</summary>
    private static bool IsTuple(JsonElement schema) =>
        schema.TryGetProperty("prefixItems", out var prefix) &&
        prefix.ValueKind == JsonValueKind.Array &&
        prefix.GetArrayLength() > 0;

    /// <summary>
    /// True when an object refuses every key it does not name, through 3.0's
    /// <c>additionalProperties</c> or the 2020-12 <c>unevaluatedProperties</c>. Both close the
    /// shape, so a bare closed object is typed as raw JSON rather than as a map that would admit
    /// the keys the document refuses.
    /// </summary>
    private static bool Closed(JsonElement schema) =>
        Refuses(schema, "additionalProperties") || Refuses(schema, "unevaluatedProperties");

    private static bool Refuses(JsonElement schema, string keyword) =>
        schema.TryGetProperty(keyword, out var value) && value.ValueKind == JsonValueKind.False;

    /// <summary>True when the schema names a fixed member list, directly or through an allOf part.</summary>
    private static bool HasProperties(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (schema.TryGetProperty("properties", out var properties) &&
            properties.ValueKind == JsonValueKind.Object &&
            properties.EnumerateObject().Any())
        {
            return true;
        }

        if (schema.TryGetProperty("allOf", out var allOf) && allOf.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in allOf.EnumerateArray())
            {
                if (HasProperties(part))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Model(string name, Func<string, string>? modelName) =>
        modelName is null ? name : modelName(name);
}
