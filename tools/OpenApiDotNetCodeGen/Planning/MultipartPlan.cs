using System.Globalization;
using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The parts a multipart body is written as, read from the schema once and shared by the
/// signature the caller sees and the form the client posts.
/// </summary>
internal static class MultipartPlan
{
    /// <summary>
    /// The parts a multipart schema names, in document order. A schema that resolves to an object
    /// with a <c>properties</c> map names one part per property — a <c>format: binary</c> property
    /// as a file part, a scalar as a text field, and anything else as a JSON part. An array is one
    /// part per entry — a scalar as text, a model or another named type as JSON — or one part
    /// holding the entries comma-joined when the part's <c>encoding</c> turns <c>explode</c> off,
    /// and the encoding's <c>contentType</c> is the media type the part is written under while the
    /// headers it declares travel on the part. A schema
    /// that names no property keeps the single <c>files[0]</c> file part, because nothing in the
    /// document says what else to send; an empty map names no part at all.
    /// </summary>
    public static List<MultipartPart> Read(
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
                    Required = body.Required,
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

        var parts = fields
            .Select(field =>
            {
                var (name, partSchema, resolved) = field;
                var encoding = PartEncoding(body.Encoding, name);
                var mediaType = PartMediaType(encoding);
                var headers = PartHeaders(encoding);
                var mapped = typer.Map(partSchema, model => settings.Contract(model), side: WireSide.Request);

                // A part whose schema carries raw bytes — `format: binary`, or a string the document
                // types as the bytes it encodes — is a file part, because no serializer writes it.
                if (SchemaTypes.IsBinary(resolved) || CsType.IsBytes(mapped))
                {
                    // A file part is required whenever the body is: the document names a part the
                    // request carries. An optional body can leave the whole form out, so its file
                    // part is optional too.
                    var parameter = Unique(singleFile ? "file" : Naming.Camel(name), used);
                    return new MultipartPart
                    {
                        Name = name,
                        Parameter = parameter,
                        FileNameParameter = Unique(
                            singleFile ? "fileName" : parameter.TrimStart('@') + "FileName",
                            used),
                        Kind = MultipartPartKind.File,
                        MediaType = mediaType,
                        Headers = headers,
                        Type = "Stream",
                        Required = body.Required,
                    };
                }

                // An array of models is one part per entry only when the part explodes; the form
                // serialization has no comma-joined form for anything but a scalar, so a part that
                // turns explode off sends the array as one JSON part.
                if (ArrayElementOf(resolved, typer, settings) is { } element)
                {
                    return new MultipartPart
                    {
                        Name = name,
                        Parameter = Unique(Naming.Camel(name), used),
                        Kind = MultipartPartKind.Many,
                        ItemKind = element.Kind,
                        Type = $"IReadOnlyList<{element.Type}>",
                        MediaType = mediaType,
                        Headers = headers,
                        Explode = Explodes(encoding),
                        Required = body.Required && required.Contains(name),
                    };
                }

                return new MultipartPart
                {
                    Name = name,
                    Parameter = Unique(Naming.Camel(name), used),
                    Kind = ScalarKind(mapped) ?? MultipartPartKind.Json,
                    Type = mapped.Text,
                    MediaType = mediaType,
                    Headers = headers,
                    Required = body.Required && required.Contains(name),
                };
            })
            .ToList();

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

    /// <summary>
    /// The headers a part's encoding declares, each with the value the document writes for it. A
    /// part header carries no value of its own — the document only types it — so the value is a
    /// literal the entry states: the header's <c>example</c>, its schema's <c>default</c> or
    /// <c>const</c>, or the single entry of its <c>enum</c>. A header with none of those is left
    /// out, and lint says so, since nothing can be sent for it.
    /// </summary>
    private static IReadOnlyList<(string Name, string Value)> PartHeaders(JsonElement? encoding) =>
        encoding is { } entry &&
            entry.TryGetProperty("headers", out var headers) &&
            headers.ValueKind == JsonValueKind.Object
                ? headers
                    .EnumerateObject()
                    .Select(header => (header.Name, Value: HeaderValue(header.Value)))
                    .Where(static header => header.Value is not null)
                    .Select(static header => (header.Name, Value: header.Value!))
                    .ToList()
                : [];

    /// <summary>The literal text a declared part header sends, or <see langword="null"/> when the document writes none.</summary>
    private static string? HeaderValue(JsonElement header)
    {
        if (header.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (header.TryGetProperty("example", out var example))
        {
            return Literal(example);
        }

        if (header.TryGetProperty("schema", out var schema) && schema.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("default", out var fallback))
            {
                return Literal(fallback);
            }

            if (schema.TryGetProperty("const", out var constant))
            {
                return Literal(constant);
            }

            if (schema.TryGetProperty("enum", out var values) &&
                values.ValueKind == JsonValueKind.Array &&
                values.GetArrayLength() == 1)
            {
                return Literal(values[0]);
            }
        }

        return null;
    }

    /// <summary>The text a scalar literal is sent as, or <see langword="null"/> for a value no header carries.</summary>
    private static string? Literal(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    };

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
    /// an entry carrying raw bytes or typed as raw JSON keeps the one part the whole array is
    /// written as.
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

        var element = typer.Map(items, model => settings.Contract(model), side: WireSide.Request);
        if (element is CsType.RawJson || CsType.IsBytes(element))
        {
            return null;
        }

        return (ScalarKind(element) ?? MultipartPartKind.Json, element.Text);
    }

    /// <summary>How a scalar type travels as a part, or <see langword="null"/> when it is not one.</summary>
    private static MultipartPartKind? ScalarKind(CsType type)
    {
        if (type is not CsType.Scalar scalar)
        {
            return null;
        }

        return scalar.Kind switch
        {
            CsType.ScalarKind.String => MultipartPartKind.Text,
            CsType.ScalarKind.Bool => MultipartPartKind.Boolean,
            CsType.ScalarKind.Int or CsType.ScalarKind.Long or CsType.ScalarKind.Double =>
                MultipartPartKind.Number,
            _ => null,
        };
    }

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
    public static IEnumerable<string> Lines(MultipartPart part)
    {
        var optional = part.Required ? string.Empty : "?";
        var fallback = part.Required ? string.Empty : " = null";
        if (part.Kind == MultipartPartKind.File)
        {
            // The stream and its file name travel together, so an optional file part defaults both.
            yield return $"Stream{optional} {part.Parameter}{fallback}";
            yield return $"string{optional} {part.FileNameParameter}{fallback}";
            yield break;
        }

        yield return $"{part.Type}{optional} {part.Parameter}{fallback}";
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