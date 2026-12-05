using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>Resolves the local JSON pointers an OpenAPI document uses for its <c>$ref</c>s.</summary>
internal static class JsonPointers
{
    /// <summary>True when the reference stays inside this document, as opposed to an external URI.</summary>
    public static bool IsLocal(string reference) =>
        reference == "#" || reference.StartsWith("#/", StringComparison.Ordinal);

    /// <summary>The node a local pointer names, or <see langword="null"/> when it does not exist.</summary>
    public static JsonElement? Resolve(JsonElement root, string reference)
    {
        if (!IsLocal(reference))
        {
            return null;
        }

        if (reference == "#")
        {
            return root;
        }

        var target = root;
        foreach (var segment in reference[2..].Split('/'))
        {
            var name = Unescape(segment);
            if (target.ValueKind == JsonValueKind.Array)
            {
                if (!TryIndex(name, target.GetArrayLength(), out var index))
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

    /// <summary>The node a local pointer names, or <see langword="null"/> when it does not exist.</summary>
    public static JsonNode? Resolve(JsonObject root, string reference)
    {
        if (!IsLocal(reference))
        {
            return null;
        }

        JsonNode? target = root;
        if (reference == "#")
        {
            return target;
        }

        foreach (var segment in reference[2..].Split('/'))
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
                    if (!TryIndex(name, array.Count, out var index))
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
    /// The element <paramref name="segment"/> indexes, when it is the RFC 6901 array form: digits with
    /// no leading zero, inside <paramref name="length"/>. A member name is never read as an index, and
    /// <c>-</c> — the patch position that names an element not yet there — resolves nothing.
    /// </summary>
    private static bool TryIndex(string segment, int length, out int index)
    {
        index = 0;
        if (segment.Length == 0 ||
            (segment.Length > 1 && segment[0] == '0') ||
            !int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ||
            parsed >= length)
        {
            return false;
        }

        index = parsed;
        return true;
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