using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The publisher a document's <c>info.contact</c> names, read so a scaffold can fill the package's
/// author and URL from the document rather than asking the author again.
/// </summary>
internal sealed record SpecContact(string? Name, string? Url)
{
    /// <summary>
    /// The contact block, or null when the document names none. A value that is blank is read as
    /// absent, so a document that leaves either field empty falls back the way a missing one does.
    /// </summary>
    public static SpecContact? Read(JsonObject? document) =>
        document?["info"] is JsonObject info && info["contact"] is JsonObject contact
            ? new SpecContact(Text(contact["name"]), Text(contact["url"]))
            : null;

    /// <summary>The string a node holds, trimmed, or null when it holds anything else or nothing.</summary>
    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && text.Trim() is { Length: > 0 } trimmed
            ? trimmed
            : null;
}