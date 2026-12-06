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
            writer = WriteMultipartPart(writer, part);
        }

        return writer.WithLine("request.Content = form;");
    }

    private static CodeWriter WriteMultipartPart(CodeWriter writer, MultipartPart part)
    {
        var name = Naming.Literal(part.Name);
        if (part.Kind == MultipartPartKind.Many)
        {
            return WriteRepeatedPart(writer, part, name);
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

        writer = writer.WithLine(part.Required ? value : $"if ({part.Parameter} is not null) {value}");
        return writer;
    }

    /// <summary>
    /// Writes an array part: one part per entry — a scalar as its text, a model or another named
    /// type as JSON — or, when the encoding turns <c>explode</c> off, one text part holding the
    /// scalars comma-joined.
    /// </summary>
    private static CodeWriter WriteRepeatedPart(CodeWriter writer, MultipartPart part, string name)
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
                    $"string.Join(\",\", {part.Parameter}.Select(item => item ? \"true\" : \"false\"))",
                MultipartPartKind.Text => $"string.Join(\",\", {part.Parameter})",
                _ => $"string.Join(\",\", {part.Parameter}.Select(item => item.ToString(CultureInfo.InvariantCulture)))",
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

        writer = writer.WithLine($"foreach (var item in {part.Parameter})");
        writer = writer.WithLine("{");
        writer = writer.WithIndent();
        writer = writer.WithLine(EntryPart(part, name));
        writer = writer.WithOutdent();
        writer = writer.WithLine("}");

        if (!part.Required)
        {
            writer = writer.WithOutdent();
            writer = writer.WithLine("}");
        }

        return writer;
    }

    private static string ItemText(MultipartPart part) => part.ItemKind switch
    {
        MultipartPartKind.Boolean => "item ? \"true\" : \"false\"",
        MultipartPartKind.Number => "item.ToString(CultureInfo.InvariantCulture)",
        _ => "item",
    };

    /// <summary>
    /// One entry of an exploded array part: a scalar written as its text, anything else as a JSON
    /// part under the media type the encoding names.
    /// </summary>
    private static string EntryPart(MultipartPart part, string name) =>
        part.ItemKind != MultipartPartKind.Json
            ? Content(part, ItemText(part), name)
            : JsonPart(part, "item", name);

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