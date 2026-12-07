namespace OpenApiDotNetCodeGen;

/// <summary>
/// Writes one form part per schema property: a file part carries the stream and its name, a
/// scalar is sent as its text, an array as one part per entry — its entries as text or JSON —
/// and a model, map or raw value as JSON. A part whose encoding declares headers carries them on
/// its content. An optional part is added only when the caller supplied it, so a missing optional
/// part is simply absent.
/// </summary>
internal static class MultipartBodyWriter
{
    /// <summary>
    /// Writes one form part per schema property: a file part carries the stream and its name, a
    /// scalar is sent as its text, an array as one part per entry — its entries as text or JSON —
    /// and a model, map or raw value as JSON. A part whose encoding declares headers carries them
    /// on its content. An optional part is added only when the caller supplied it, so a missing
    /// optional part is simply absent.
    /// </summary>
    public static CodeWriter Write(CodeWriter writer, OperationPlan plan)
    {
        writer = writer.WithLine("var form = new MultipartFormDataContent();");
        foreach (var part in plan.MultipartParts)
        {
            writer = WriteMultipartPart(writer, plan, part);
        }

        // An optional body is sent only when a part was supplied, so omitting the whole body leaves
        // the request without content rather than carrying an empty form. The form is wrapped so the
        // bytes the transport copies are reported to the caller's progress argument.
        return plan.Operation.Body is { Required: true }
            ? writer.WithLine($"request.Content = Progress(form, {plan.Progress});")
            : writer.WithLine($"if (form.Any()) request.Content = Progress(form, {plan.Progress});");
    }

    private static CodeWriter WriteMultipartPart(CodeWriter writer, OperationPlan plan, MultipartPart part)
    {
        if (part.Kind == MultipartPartKind.Many)
        {
            return WriteRepeatedPart(writer, part, plan.EntryVariable(part.Name));
        }

        var value = part.Kind switch
        {
            MultipartPartKind.File => FileContent(part),
            MultipartPartKind.Text =>
                TextContent(part, part.Parameter),
            MultipartPartKind.Number =>
                TextContent(part, $"{part.Parameter}{(part.Required ? string.Empty : ".Value")}.ToString(CultureInfo.InvariantCulture)"),
            MultipartPartKind.Boolean =>
                TextContent(part, $"{part.Parameter}{(part.Required ? string.Empty : ".Value")} ? \"true\" : \"false\""),
            MultipartPartKind.Json when part.Type == "JsonElement" =>
                TextContent(part, $"{part.Parameter}{(part.Required ? string.Empty : ".Value")}.GetRawText()", "application/json"),
            _ => JsonContent(part, part.Parameter),
        };

        // A file part is one part only when the caller supplies both halves: the stream and the name
        // it is sent under. Every other part travels on its own value.
        var guard = part is { Kind: MultipartPartKind.File, FileNameParameter: { } fileName }
            ? $"{part.Parameter} is not null && {fileName} is not null"
            : $"{part.Parameter} is not null";
        var add = Add(part, value, part.Kind == MultipartPartKind.File ? part.FileNameParameter : null);
        writer = writer.WithLine(part.Required ? add : $"if ({guard}) {add}");
        return writer;
    }

    /// <summary>
    /// Writes an array part: one part per entry — a scalar as its text, a model or another named
    /// type as JSON — or, when the encoding turns <c>explode</c> off, one text part holding the
    /// scalars comma-joined. The loop variable is named after the part, so the body reads what it
    /// walks rather than a generic <c>item</c>.
    /// </summary>
    private static CodeWriter WriteRepeatedPart(CodeWriter writer, MultipartPart part, string entry)
    {
        if (!part.Explode)
        {
            // Only a scalar has a comma-joined form; an array of models is one JSON value.
            if (part.ItemKind == MultipartPartKind.Json)
            {
                var value = JsonContent(part, part.Parameter);
                return writer.WithLine(part.Required
                    ? Add(part, value, null)
                    : $"if ({part.Parameter} is not null) {Add(part, value, null)}");
            }

            var joined = part.ItemKind switch
            {
                MultipartPartKind.Boolean =>
                    $"string.Join(\",\", {part.Parameter}.Select({entry} => {entry} ? \"true\" : \"false\"))",
                MultipartPartKind.Text => $"string.Join(\",\", {part.Parameter})",
                _ => $"string.Join(\",\", {part.Parameter}.Select({entry} => {entry}.ToString(CultureInfo.InvariantCulture)))",
            };
            var joinedPart = Add(part, TextContent(part, joined), null);
            return writer.WithLine(part.Required
                ? joinedPart
                : $"if ({part.Parameter} is not null) {joinedPart}");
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
        writer = writer.WithLine(EntryPart(part, entry));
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
    private static string EntryPart(MultipartPart part, string entry) =>
        Add(
            part,
            part.ItemKind != MultipartPartKind.Json
                ? TextContent(part, ItemText(part, entry))
                : JsonContent(part, entry),
            null);

    /// <summary>
    /// One <c>form.Add</c> statement, under the part's own name: the content it travels as, the
    /// headers its encoding declares, and — for a file part — the name the file is sent under.
    /// </summary>
    private static string Add(MultipartPart part, string content, string? fileName)
    {
        var carried = part.Headers.Count == 0 ? content : WithHeaders(part, content);
        var name = Naming.Literal(part.Name);
        return fileName is null
            ? $"form.Add({carried}, \"{name}\");"
            : $"form.Add({carried}, \"{name}\", {fileName});";
    }

    /// <summary>The content expression with the part headers the encoding declares added to it.</summary>
    private static string WithHeaders(MultipartPart part, string content) =>
        $"WithHeaders({content}, {string.Join(", ", part.Headers.Select(static header => $"(\"{Naming.Literal(header.Name)}\", \"{Naming.Literal(header.Value)}\")"))})";

    private static string FileContent(MultipartPart part) =>
        part.MediaType is null
            ? $"new StreamContent({part.Parameter})"
            : $"new StreamContent({part.Parameter}) {{ Headers = {{ ContentType = MediaTypeHeaderValue.Parse(\"{MediaTypeLiteral(part)}\") }} }}";

    private static string TextContent(MultipartPart part, string text, string? fallback = null) =>
        (part.MediaType ?? fallback) is { } mediaType
            ? $"new StringContent({text}, Encoding.UTF8, \"{Naming.Literal(mediaType)}\")"
            : $"new StringContent({text}, Encoding.UTF8)";

    private static string JsonContent(MultipartPart part, string value) =>
        part.MediaType is null
            ? $"JsonBody({value})"
            : $"JsonBody({value}, \"{MediaTypeLiteral(part)}\")";

    private static string? MediaTypeLiteral(MultipartPart part) =>
        part.MediaType is null ? null : Naming.Literal(part.MediaType);
}