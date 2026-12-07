using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// What a delivery's body is read as, for both halves of the hosting path: a webhook the provider
/// sends and a callback the server delivers to are typed from the operation the document writes, so
/// the payload a receiver reads and the media types it accepts are decided once here.
/// </summary>
internal static class DeliveryPayload
{
    /// <summary>
    /// The type a delivery's payload is read as: the class the loader registered for an inline body,
    /// the component's own type for a body written as a <c>$ref</c>, the base a union shares, the
    /// list of entries for a sequence, and raw JSON when the document types none. An operation whose
    /// body is not JSON carries nothing to receive, so it answers <see langword="null"/>.
    /// </summary>
    /// <param name="operation">The operation the server runs when the delivery is sent.</param>
    /// <param name="source">The plan the component types are read from.</param>
    /// <returns>The payload type and whether the document names it.</returns>
    internal static (string Type, bool Named)? Read(OperationInfo operation, DocumentPlan source)
    {
        if (operation.Body is not { Kind: BodyKind.Json } body)
        {
            return null;
        }

        // A sequence is delivered as its entries, so the receiver reads the list of them.
        if (body.IsSequence)
        {
            return body.Model is { } entry
                ? ($"IReadOnlyList<{entry}>", true)
                : ("JsonElement", false);
        }

        if (body.Schema.ValueKind != JsonValueKind.Object)
        {
            return ("JsonElement", false);
        }

        // A body written as a JSON array is delivered as its entries, the way a client sends one, so
        // the receiver reads the list rather than one entry of the delivery.
        if (SchemaTypes.Name(body.Schema) == "array" && body.Schema.TryGetProperty("items", out var items))
        {
            var element = SchemaTypes.Reference(items) is { } item && source.TypeNameOf(item) is { } namedEntry
                ? namedEntry
                : body.Model;
            return element is { } entry
                ? ($"IReadOnlyList<{entry}>", true)
                : ("JsonElement", false);
        }

        if (SchemaTypes.Reference(body.Schema) is { } reference && source.TypeNameOf(reference) is { } named)
        {
            return (named, true);
        }

        return body.Model is { } model
            ? (model, true)
            : source.UnionTypeName(body.Schema) is { } union
                ? (union, true)
                : ("JsonElement", false);
    }

    /// <summary>
    /// The media types a delivery declares for its body, narrowed to the ones read as JSON: a
    /// receiver deserializes the delivery, so a representation the document writes another way is
    /// not one it could read. A body whose content map was not read keeps the media type the
    /// generator selected, so a tree written before this list existed still dispatches.
    /// </summary>
    /// <param name="operation">The operation the server runs when the delivery is sent.</param>
    /// <returns>The media types a delivery is accepted in.</returns>
    internal static IReadOnlyList<string> ContentTypes(OperationInfo operation) =>
        operation.Body is { } body
            ? body.ContentTypes
                .Where(MediaTypes.IsJson)
                .DefaultIfEmpty(body.ContentType)
                .ToList()
            : [];
}