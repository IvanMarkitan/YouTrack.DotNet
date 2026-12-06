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
        if (body.Schema.ValueKind == JsonValueKind.Object)
        {
            if (SchemaTypes.Reference(body.Schema) is { } reference &&
                typeName(reference) is { } named)
            {
                return Contract(named, settings);
            }

            // An inline object body is registered as a model of its own by the loader.
            if (body.Kind == BodyKind.Json &&
                SchemaTypes.Name(body.Schema) == "array" &&
                body.Schema.TryGetProperty("items", out var items))
            {
                if (ArrayElement(items, typeName, unionType, body.Model) is { } element)
                {
                    return $"List<{Contract(element, settings)}>";
                }
            }

            if (body.Model is { } inline)
            {
                return Contract(inline, settings);
            }

            if (unionType(body.Schema) is { } union)
            {
                return Contract(union, settings);
            }

            // A map root writes no class: the loader registers it as a scalar root, so the body is
            // typed from its value schema the way the same map at a property already is.
            if (typer.Dictionary(body.Schema, name => Contract(name, settings)) is { } mapped)
            {
                return mapped;
            }

            // Every other component root that writes no class — a scalar, an enum, a boolean or an
            // array — is typed by its shape, as the same reference at a property already is. A
            // binary payload keeps JsonElement: its bytes are not the string the schema says.
            if (body.Kind == BodyKind.Json &&
                !SchemaTypes.IsBinary(typer.Dereference(body.Schema)))
            {
                var shape = typer.Map(body.Schema, name => Contract(name, settings));
                if (shape.Name != "JsonElement")
                {
                    return shape.Name;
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
        string? inline = null) =>
        inline ?? (SchemaTypes.Reference(items) is { } reference
            ? typeName(reference)
            : unionType(items));

    /// <summary>
    /// The signature of the selected response. A response that declares a non-empty
    /// <c>headers</c> map is wrapped in an <c>ApiResponse</c> envelope, because a bare return type
    /// has nowhere to put a header; a response with headers and no body is no longer void for the
    /// same reason.
    /// </summary>
    public static ResponseTypeInfo Response(
        ResponseInfo response,
        Func<string, string?> typeName,
        Func<JsonElement, string?> unionType,
        SchemaTyper typer,
        CodeGenSettings settings)
    {
        var body = Body(response, typeName, unionType, typer, settings);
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

    private static ResponseTypeInfo Body(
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
        if (SchemaTypes.Name(schema.Value) == "array")
        {
            var element = schema.Value.TryGetProperty("items", out var items)
                ? ArrayElement(items, typeName, unionType, response.Model) is { } named
                    ? Contract(named, settings)
                    : "JsonElement"
                : "JsonElement";
            return new ResponseTypeInfo(ResponseKind.Array, element, $"Task<IReadOnlyList<{element}>>");
        }

        if (response.Model is { } inline)
        {
            return new ResponseTypeInfo(ResponseKind.Single, Contract(inline, settings), $"Task<{Contract(inline, settings)}>");
        }

        // A map root writes no class, so the response is typed from its value schema.
        if (typer.Dictionary(schema.Value, name => Contract(name, settings)) is { } mapped)
        {
            return new ResponseTypeInfo(ResponseKind.Single, mapped, $"Task<{mapped}>");
        }

        // A scalar, enum, boolean or array root writes no class either; the reference is typed by
        // the shape it names, as the same reference at a property already is.
        var shape = SchemaTypes.Reference(schema.Value) is not null &&
            !SchemaTypes.IsBinary(typer.Dereference(schema.Value))
            ? typer.Map(schema.Value, name => Contract(name, settings))
            : new CsType("JsonElement", IsReference: false, AlwaysNullable: true);
        if (shape.Name != "JsonElement")
        {
            if (shape.Name.StartsWith("List<", StringComparison.Ordinal) &&
                shape.Name.EndsWith('>'))
            {
                var element = shape.Name["List<".Length..^1];
                return new ResponseTypeInfo(ResponseKind.Array, element, $"Task<IReadOnlyList<{element}>>");
            }

            return new ResponseTypeInfo(ResponseKind.Single, shape.Name, $"Task<{shape.Name}>");
        }

        return new ResponseTypeInfo(ResponseKind.Single, "JsonElement", "Task<JsonElement>");
    }

    /// <summary>The SDK files import the contracts namespace, so a model named after a BCL type
    /// (a Stripe schema called <c>File</c>) would be ambiguous with it. Qualify model references.</summary>
    private static string Contract(string name, CodeGenSettings settings) => settings.Contract(name);
}