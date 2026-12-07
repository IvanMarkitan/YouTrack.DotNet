using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The <c>externalDocs</c> block a document, a tag or an operation writes: a pointer at the prose
/// about the API that the document itself does not carry. A scaffold writes the link it names, so a
/// reader of the generated tree can reach the page the API's own author wrote.
/// </summary>
internal static class SpecExternalDocs
{
    /// <summary>
    /// The URL an object's <c>externalDocs</c> names, or null when it names none. A value that is
    /// blank, is not a string, or does not parse as an absolute URI is read as absent, so nothing
    /// writes a link a reader could not follow.
    /// </summary>
    public static string? Url(JsonElement owner) =>
        owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty("externalDocs", out var docs) &&
        docs.ValueKind == JsonValueKind.Object &&
        docs.TryGetProperty("url", out var url) &&
        url.ValueKind == JsonValueKind.String
            ? Readable(url.GetString())
            : null;

    /// <summary>
    /// The same URL read from the document object a run keeps after the repair passes, so a shell
    /// that fills a scaffold field reads the text a later stage would.
    /// </summary>
    public static string? Url(JsonObject? owner) =>
        owner?["externalDocs"] is JsonObject docs &&
        docs["url"] is JsonValue value &&
        value.TryGetValue<string>(out var text)
            ? Readable(text)
            : null;

    /// <summary>
    /// The text as the URL it is, or null when it is blank or not one a reader can follow. Only an
    /// absolute URI is written: a relative page has no host to resolve against in an XML comment or
    /// a readme.
    /// </summary>
    private static string? Readable(string? text) =>
        text?.Trim() is { Length: > 0 } trimmed && Uri.TryCreate(trimmed, UriKind.Absolute, out _)
            ? trimmed
            : null;
}