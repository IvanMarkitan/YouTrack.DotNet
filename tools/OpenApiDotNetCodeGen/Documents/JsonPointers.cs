using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Resolves the references an OpenAPI document writes for its <c>$ref</c>s: a JSON pointer, an
/// <c>$anchor</c> a subschema declares, or a URI one of its <c>$id</c>s names.
/// </summary>
internal static class JsonPointers
{
    /// <summary>
    /// True when the reference names a fragment of this document rather than another document: a
    /// JSON pointer, or a plain-name fragment naming an <c>$anchor</c>. A reference that writes a
    /// URI can only be told apart from a remote one by reading the document, because whether it
    /// names an <c>$id</c> depends on what the document declares.
    /// </summary>
    public static bool IsLocal(string reference) =>
        reference.StartsWith("#", StringComparison.Ordinal);

    /// <summary>
    /// The node a reference names, or <see langword="null"/> when it names nothing: a JSON pointer,
    /// an <c>$anchor</c> such as <c>#tag</c>, or a URI a subschema declares as its <c>$id</c>, with
    /// a pointer or an anchor fragment after it. A URI no <c>$id</c> in the document declares is a
    /// remote target and stays unresolved.
    /// </summary>
    public static JsonElement? Resolve(JsonElement root, string reference)
    {
        if (reference.StartsWith("#", StringComparison.Ordinal))
        {
            return reference == "#" ? root : Fragment(root, reference[1..]);
        }

        var hash = reference.IndexOf('#');
        var uri = hash < 0 ? reference : reference[..hash];
        if (uri.Length == 0 || Identified(root, uri) is not { } identified)
        {
            return null;
        }

        return hash < 0 || hash == reference.Length - 1
            ? identified
            : Fragment(identified, reference[(hash + 1)..]);
    }

    /// <summary>
    /// The node a reference names, or <see langword="null"/> when it names nothing: a JSON pointer,
    /// an <c>$anchor</c> such as <c>#tag</c>, or a URI a subschema declares as its <c>$id</c>, with
    /// a pointer or an anchor fragment after it. A URI no <c>$id</c> in the document declares is a
    /// remote target and stays unresolved.
    /// </summary>
    public static JsonNode? Resolve(JsonObject root, string reference)
    {
        if (reference.StartsWith("#", StringComparison.Ordinal))
        {
            return reference == "#" ? root : Fragment(root, reference[1..]);
        }

        var hash = reference.IndexOf('#');
        var uri = hash < 0 ? reference : reference[..hash];
        if (uri.Length == 0 || Identified(root, uri) is not { } identified)
        {
            return null;
        }

        return hash < 0 || hash == reference.Length - 1
            ? identified
            : Fragment(identified, reference[(hash + 1)..]);
    }

    /// <summary>The node a fragment names: a pointer when it begins with a slash, an anchor otherwise.</summary>
    private static JsonElement? Fragment(JsonElement root, string fragment) =>
        fragment.StartsWith("/", StringComparison.Ordinal)
            ? Walk(root, fragment[1..])
            : Anchor(root, fragment);

    /// <summary>The node a fragment names: a pointer when it begins with a slash, an anchor otherwise.</summary>
    private static JsonNode? Fragment(JsonNode? root, string fragment) =>
        fragment.StartsWith("/", StringComparison.Ordinal)
            ? Walk(root, fragment[1..])
            : Anchor(root, fragment);

    /// <summary>
    /// The node <paramref name="pointer"/> reaches from <paramref name="target"/>, or
    /// <see langword="null"/> when a segment names no member or index.
    /// </summary>
    private static JsonElement? Walk(JsonElement target, string pointer)
    {
        foreach (var segment in pointer.Split('/'))
        {
            var name = Unescape(segment);
            if (target.ValueKind == JsonValueKind.Array)
            {
                if (Index(name, target.GetArrayLength()) is not { } index)
                {
                    return null;
                }

                target = target.EnumerateArray().ElementAt(index);
            }
            else if (target.ValueKind != JsonValueKind.Object || !target.TryGetProperty(name, out target))
            {
                return null;
            }
        }

        return target;
    }

    /// <summary>
    /// The node <paramref name="pointer"/> reaches from <paramref name="target"/>, or
    /// <see langword="null"/> when a segment names no member or index.
    /// </summary>
    private static JsonNode? Walk(JsonNode? target, string pointer)
    {
        foreach (var segment in pointer.Split('/'))
        {
            var name = Unescape(segment);
            switch (target)
            {
                case JsonObject item:
                    if (!item.TryGetPropertyValue(name, out target))
                    {
                        return null;
                    }

                    break;
                case JsonArray array:
                    if (Index(name, array.Count) is not { } index)
                    {
                        return null;
                    }

                    target = array[index];
                    break;
                default:
                    return null;
            }
        }

        return target;
    }

    /// <summary>
    /// The object declaring <paramref name="name"/> as its <c>$anchor</c>, or as a plain-name
    /// <c>$id</c>, which is how a draft before 2020-12 wrote the same name. An empty name is the
    /// whole document and names no anchor.
    /// </summary>
    private static JsonElement? Anchor(JsonElement node, string name) =>
        name.Length == 0
            ? null
            : Find(node, candidate =>
                string.Equals(Text(candidate, "$anchor"), name, StringComparison.Ordinal) ||
                string.Equals(Text(candidate, "$id"), "#" + name, StringComparison.Ordinal));

    /// <summary>
    /// The object declaring <paramref name="name"/> as its <c>$anchor</c>, or as a plain-name
    /// <c>$id</c>, which is how a draft before 2020-12 wrote the same name. An empty name is the
    /// whole document and names no anchor.
    /// </summary>
    private static JsonNode? Anchor(JsonNode? node, string name) =>
        name.Length == 0
            ? null
            : Find(node, candidate =>
                string.Equals(Text(candidate, "$anchor"), name, StringComparison.Ordinal) ||
                string.Equals(Text(candidate, "$id"), "#" + name, StringComparison.Ordinal));

    /// <summary>The node declaring <paramref name="uri"/> as its <c>$id</c>, or <see langword="null"/>.</summary>
    private static JsonElement? Identified(JsonElement node, string uri) =>
        Find(node, candidate => string.Equals(Text(candidate, "$id"), uri, StringComparison.Ordinal));

    /// <summary>The node declaring <paramref name="uri"/> as its <c>$id</c>, or <see langword="null"/>.</summary>
    private static JsonNode? Identified(JsonNode? node, string uri) =>
        Find(node, candidate => string.Equals(Text(candidate, "$id"), uri, StringComparison.Ordinal));

    /// <summary>
    /// The first node in document order that <paramref name="match"/> accepts, the root included,
    /// or <see langword="null"/> when no node does.
    /// </summary>
    private static JsonElement? Find(JsonElement node, Func<JsonElement, bool> match)
    {
        if (match(node))
        {
            return node;
        }

        switch (node.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in node.EnumerateObject())
                {
                    if (Find(property.Value, match) is { } found)
                    {
                        return found;
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in node.EnumerateArray())
                {
                    if (Find(item, match) is { } found)
                    {
                        return found;
                    }
                }

                break;
        }

        return null;
    }

    /// <summary>
    /// The first node in document order that <paramref name="match"/> accepts, the root included,
    /// or <see langword="null"/> when no node does.
    /// </summary>
    private static JsonNode? Find(JsonNode? node, Func<JsonNode, bool> match)
    {
        if (node is null)
        {
            return null;
        }

        if (match(node))
        {
            return node;
        }

        switch (node)
        {
            case JsonObject item:
                foreach (var property in item)
                {
                    if (Find(property.Value, match) is { } found)
                    {
                        return found;
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    if (Find(item, match) is { } found)
                    {
                        return found;
                    }
                }

                break;
        }

        return null;
    }

    /// <summary>The string a node writes under <paramref name="property"/>, or <see langword="null"/>.</summary>
    private static string? Text(JsonElement node, string property) =>
        node.ValueKind == JsonValueKind.Object &&
        node.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>The string a node writes under <paramref name="property"/>, or <see langword="null"/>.</summary>
    private static string? Text(JsonNode? node, string property) =>
        node is JsonObject item &&
        item[property] is JsonValue value &&
        value.TryGetValue<string>(out var found)
            ? found
            : null;

    /// <summary>
    /// The element <paramref name="segment"/> indexes, when it is the RFC 6901 array form: digits with
    /// no leading zero, inside <paramref name="length"/>. A member name is never read as an index, and
    /// <c>-</c> — the patch position that names an element not yet there — resolves nothing.
    /// </summary>
    private static int? Index(string segment, int length)
    {
        if (segment.Length == 0 ||
            (segment.Length > 1 && segment[0] == '0') ||
            !int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ||
            parsed >= length)
        {
            return null;
        }

        return parsed;
    }

    /// <summary>
    /// The member name <paramref name="segment"/> writes: RFC 6901 §6 puts a pointer inside a URI
    /// fragment, so its escapes are percent-decoded before the <c>~1</c>/<c>~0</c> pair is read.
    /// </summary>
    private static string Unescape(string segment) =>
        Uri.UnescapeDataString(segment)
            .Replace("~1", "/", StringComparison.Ordinal)
            .Replace("~0", "~", StringComparison.Ordinal);
}