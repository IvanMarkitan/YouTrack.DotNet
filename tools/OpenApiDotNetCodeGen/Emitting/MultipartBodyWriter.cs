namespace OpenApiDotNetCodeGen;

/// <summary>
/// Writes one form part per schema property: a file part carries the stream and its name, a
/// scalar is sent as its text, an array as one part per entry — its entries as text or JSON —
/// and a model, map or raw value as JSON. An optional part is added only when the caller
/// supplied it, so a missing optional part is simply absent.
/// </summary>
internal static class MultipartBodyWriter
{
    /// <summary>
    /// Writes one form part per schema property: a file part carries the stream and its name, a
    /// scalar is sent as its text, an array as one part per entry — its entries as text or JSON —
    /// and a model, map or raw value as JSON. An optional part is added only when the caller
    /// supplied it, so a missing optional part is simply absent.
    /// </summary>
    public static CodeWriter Write(CodeWriter writer, OperationPlan plan)
    {
        writer = writer.WithLine("var form = new MultipartFormDataContent();");
        foreach (var part in plan.MultipartParts)
        {
            writer = WriteMultipartPart(writer, plan, part);
        }

        // An optional body is sent only when a part was supplied, so omitting the whole body leaves
        // the request without content rather than carrying an empty form.
        return plan.Operation.Body is { Required: true }
            ? writer.WithLine("request.Content = form;")
            : writer.WithLine("if (form.Any()) request.Content = form;");
    }

    private static CodeWriter WriteMultipartPart(CodeWriter writer, OperationPlan plan, MultipartPart part)
    {
        var name = Naming.Literal(part.Name);
        if (part.Kind == MultipartPartKind.Many)
        {
            return WriteRepeatedPart(writer, part, name, plan.EntryVariable(part.Name));
        }

        var mediaType = MediaTypeLiteral(part);
        var value = part.Kind switch
        {
            MultipartPartKind.File when part.MediaType is null =>
                $"form.Add(new StreamContent({part.Parameter}), \"{name}\", {part.FileNameParameter});",
            MultipartPartKind.File =>
                $"form.Add(new StreamContent({part.Parameter}) {{ Headers = {{ ContentType = MediaTypeHeaderValue.Parse(\"{mediaType}\") }} }}, \"{name}\", {part.FileNameParameter});",
            MultipartPartKind.Text =>
                Content(part, part.Parameter, name),
            MultipartPartKind.Number =>
                Content(part, $"{part.Parameter}{(part.Required ? string.Empty : ".Value")}.ToString(CultureInfo.InvariantCulture)", name),
            MultipartPartKind.Boolean =>
                Content(part, $"{part.Parameter}{(part.Required ? string.Empty : ".Value")} ? \"true\" : \"false\"", name),
            MultipartPartKind.Json when part.Type == "JsonElement" =>
                $"form.Add(new StringContent({part.Parameter}{(part.Required ? string.Empty : ".Value")}.GetRawText(), Encoding.UTF8, \"{mediaType ?? "application/json"}\"), \"{name}\");",
            _ => part.MediaType is null
                ? $"form.Add(JsonBody({part.Parameter}), \"{name}\");"
                : $"form.Add(JsonBody({part.Parameter}, \"{mediaType}\"), \"{name}\");",
        };

        // A file part is one part only when the caller supplies both halves: the stream and the name
        // it is sent under. Every other part travels on its own value.
        var guard = part is { Kind: MultipartPartKind.File, FileNameParameter: { } fileName }
            ? $"{part.Parameter} is not null && {fileName} is not null"
            : $"{part.Parameter} is not null";
        writer = writer.WithLine(part.Required ? value : $"if ({guard}) {value}");
        return writer;
    }

    /// <summary>
    /// Writes an array part: one part per entry — a scalar as its text, a model or another named
    /// type as JSON — or, when the encoding turns <c>explode</c> off, one text part holding the
    /// scalars comma-joined. The loop variable is named after the part, so the body reads what it
    /// walks rather than a generic <c>item</c>.
    /// </summary>
    private static CodeWriter WriteRepeatedPart(CodeWriter writer, MultipartPart part, string name, string entry)
    {
        if (!part.Explode)
        {
            // Only a scalar has a comma-joined form; an array of models is one JSON value.
            if (part.ItemKind == MultipartPartKind.Json)
            {
                var value = JsonPart(part, part.Parameter, name);
                return writer.WithLine(part.Required
                    ? value
                    : $"if ({part.Parameter} is not null) {value}");
            }

            var joined = part.ItemKind switch
            {
                MultipartPartKind.Boolean =>
                    $"string.Join(\",\", {part.Parameter}.Select({entry} => {entry} ? \"true\" : \"false\"))",
                MultipartPartKind.Text => $"string.Join(\",\", {part.Parameter})",
                _ => $"string.Join(\",\", {part.Parameter}.Select({entry} => {entry}.ToString(CultureInfo.InvariantCulture)))",
            };
            return writer.WithLine(part.Required
                ? Content(part, joined, name)
                : $"if ({part.Parameter} is not null) {Content(part, joined, name)}");
        }

        if (!part.Required)
        {
            writer = writer.WithLine($"if ({part.Parameter} is not null)");
            writer = writer.WithLine("{");
            writer = writer.WithIndent();
        }

        writer = writer.WithLine($"foreach (var {entry} in {part.Parameter})");
        writer = writer.WithLine("{");
        writer = writer.WithIndent();
        writer = writer.WithLine(EntryPart(part, entry, name));
        writer = writer.WithOutdent();
        writer = writer.WithLine("}");

        if (!part.Required)
        {
            writer = writer.WithOutdent();
            writer = writer.WithLine("}");
        }

        return writer;
    }

    private static string ItemText(MultipartPart part, string entry) => part.ItemKind switch
    {
        MultipartPartKind.Boolean => $"{entry} ? \"true\" : \"false\"",
        MultipartPartKind.Number => $"{entry}.ToString(CultureInfo.InvariantCulture)",
        _ => entry,
    };

    /// <summary>
    /// One entry of an exploded array part: a scalar written as its text, anything else as a JSON
    /// part under the media type the encoding names.
    /// </summary>
    private static string EntryPart(MultipartPart part, string entry, string name) =>
        part.ItemKind != MultipartPartKind.Json
            ? Content(part, ItemText(part, entry), name)
            : JsonPart(part, entry, name);

    private static string JsonPart(MultipartPart part, string value, string name) =>
        part.MediaType is null
            ? $"form.Add(JsonBody({value}), \"{name}\");"
            : $"form.Add(JsonBody({value}, \"{MediaTypeLiteral(part)}\"), \"{name}\");";

    private static string Content(MultipartPart part, string text, string name) =>
        part.MediaType is null
            ? $"form.Add(new StringContent({text}, Encoding.UTF8), \"{name}\");"
            : $"form.Add(new StringContent({text}, Encoding.UTF8, \"{MediaTypeLiteral(part)}\"), \"{name}\");";

    private static string? MediaTypeLiteral(MultipartPart part) =>
        part.MediaType is null ? null : Naming.Literal(part.MediaType);
}