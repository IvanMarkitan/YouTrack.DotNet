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

internal readonly record struct ResponseTypeInfo(
    ResponseKind Kind,
    string Element,
    string Signature,
    string Completion);


/// <summary>
/// The signature an operation returns and the type its body is passed as, decided from the
/// document's schemas once so the interface and the client never describe a response twice.
/// </summary>
internal static class ResponseTyping
{
    public static string RequestBody(
        BodyInfo body,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        if (body.IsSequence)
        {
            // A sequential representation declares the schema of one entry instead of the whole
            // value, so the body is the sequence of that entry: the model it names, or the shape
            // a scalar entry is typed by.
            return ArrayElement(body.ItemSchema, typeName, unionType, typer, WireSide.Request, body.Model)
                is { } entry
                ? $"List<{Contract(entry, settings)}>"
                : $"List<{typer.Map(body.ItemSchema, name => Contract(name, settings), side: WireSide.Request).Text}>";
        }

        if (body.Schema.ValueKind == JsonValueKind.Object)
        {
            if (SchemaTypes.Reference(body.Schema) is { } reference &&
                typeName(reference) is { } named)
            {
                return Contract(typer.Type(named, WireSide.Request), settings);
            }

            // An inline object body is registered as a model of its own by the loader.
            if (body.Kind == BodyKind.Json &&
                SchemaTypes.Name(body.Schema) == "array" &&
                body.Schema.TryGetProperty("items", out var items))
            {
                if (ArrayElement(items, typeName, unionType, typer, WireSide.Request, body.Model) is { } element)
                {
                    return $"List<{Contract(element, settings)}>";
                }
            }

            if (body.Model is { } inline)
            {
                return Contract(typer.Type(inline, WireSide.Request), settings);
            }

            if (unionType(body.Schema) is { } union)
            {
                return Contract(typer.Type(union, WireSide.Request), settings);
            }

            // A map root writes no class: the loader registers it as a scalar root, so the body is
            // typed from its value schema the way the same map at a property already is.
            if (typer.Dictionary(body.Schema, name => Contract(name, settings), WireSide.Request) is { } mapped)
            {
                return mapped;
            }

            // Every other component root that writes no class — a scalar, an enum, a boolean or an
            // array — is typed by its shape, as the same reference at a property already is. A
            // payload of raw bytes keeps JsonElement: the serializer writes no metadata for bytes.
            if (body.Kind == BodyKind.Json &&
                !SchemaTypes.IsBinary(typer.Dereference(body.Schema)))
            {
                var shape = typer.Map(body.Schema, name => Contract(name, settings), side: WireSide.Request);
                if (shape is not CsType.RawJson && !CsType.IsBytes(shape))
                {
                    return shape.Text;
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
        SchemaTyper typer,
        WireSide side,
        string? inline = null) =>
        inline is not null
            ? typer.Type(inline, side)
            : SchemaTypes.Reference(items) is { } reference
                ? typeName(reference) is { } named ? typer.Type(named, side) : null
                : unionType(items) is { } union ? typer.Type(union, side) : null;

    /// <summary>
    /// The signature of the selected response. Every operation answers an <c>ApiResponse</c> envelope,
    /// which carries the status code and headers beside the body, so a caller always has the status
    /// available and a header has somewhere to go whether or not the document declares one. The
    /// completion option is settled here too, beside the type: the emitter writes the recorded one
    /// into the call instead of deciding it again.
    /// </summary>
    public static ResponseTypeInfo Response(
        ResponseInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        var (kind, element) = Body(response, typeName, unionType, typer, settings);
        var signature = kind switch
        {
            ResponseKind.Void => "Task<ApiResponse>",
            ResponseKind.Array => $"Task<ApiResponse<IReadOnlyList<{element}>>>",
            ResponseKind.Text => "Task<ApiResponse<string>>",
            ResponseKind.Binary => settings.BufferBinary
                ? "Task<ApiResponse<byte[]>>"
                : "Task<ApiResponse<Stream>>",
            _ => $"Task<ApiResponse<{element}>>",
        };
        // A buffered body is read whole as soon as the send returns, so the transport may wait for
        // the content; a stream is handed to the caller unread, so only the headers may be awaited.
        var completion = kind == ResponseKind.Binary && element == "Stream"
            ? "HttpCompletionOption.ResponseHeadersRead"
            : "HttpCompletionOption.ResponseContentRead";
        return new ResponseTypeInfo(kind, element, signature, completion);
    }

    private static (ResponseKind Kind, string Element) Body(
        ResponseInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        switch (MediaTypes.KindOf(response.ContentType, response.Schema ?? default))
        {
            case BodyKind.Binary:
                return (ResponseKind.Binary, settings.BufferBinary ? "byte[]" : "Stream");
            case BodyKind.Text or BodyKind.Form or BodyKind.Multipart or BodyKind.Other:
                return (ResponseKind.Text, "string");
        }

        var schema = response.Schema;
        if (schema is null)
        {
            // A selected JSON representation without a schema still declares a body, so it is
            // carried as JsonElement; only a response that selected nothing is void.
            return response.HasContent
                ? (ResponseKind.Single, "JsonElement")
                : (ResponseKind.Void, string.Empty);
        }

        if (schema.Value.ValueKind != JsonValueKind.Object)
        {
            return (ResponseKind.Single, "JsonElement");
        }

        if (SchemaTypes.Reference(schema.Value) is { } reference &&
            typeName(reference) is { } referenced)
        {
            return (ResponseKind.Single, Contract(referenced, settings));
        }

        if (unionType(schema.Value) is { } union)
        {
            return (ResponseKind.Single, Contract(union, settings));
        }

        // An inline object response is registered as a model of its own by the loader.
        if (SchemaTypes.Name(schema.Value) == "array")
        {
            var element = schema.Value.TryGetProperty("items", out var items)
                ? ArrayElement(items, typeName, unionType, typer, WireSide.Response, response.Model) is { } named
                    ? Contract(named, settings)
                    : "JsonElement"
                : "JsonElement";
            return (ResponseKind.Array, element);
        }

        if (response.Model is { } inline)
        {
            return (ResponseKind.Single, Contract(inline, settings));
        }

        // A map root writes no class, so the response is typed from its value schema.
        if (typer.Dictionary(schema.Value, name => Contract(name, settings)) is { } mapped)
        {
            return (ResponseKind.Single, mapped);
        }

        // A scalar, enum, boolean or array root writes no class either; the reference is typed by
        // the shape it names, as the same reference at a property already is. A payload of raw
        // bytes keeps JsonElement, because the serializer writes no metadata for bytes.
        var shape = SchemaTypes.Reference(schema.Value) is not null &&
            !SchemaTypes.IsBinary(typer.Dereference(schema.Value))
            ? typer.Map(schema.Value, name => Contract(name, settings))
            : CsType.Raw;
        if (CsType.IsBytes(shape))
        {
            return (ResponseKind.Single, "JsonElement");
        }

        if (shape is CsType.List list)
        {
            return (ResponseKind.Array, list.ElementText);
        }

        return (ResponseKind.Single, shape.Text);
    }

    /// <summary>The SDK files import the contracts namespace, so a model named after a BCL type
    /// (a Stripe schema called <c>File</c>) would be ambiguous with it. Qualify model references.</summary>
    private static string Contract(string name, CodeGenSettings settings) => settings.Contract(name);
}