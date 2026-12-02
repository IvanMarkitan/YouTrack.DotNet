using System.Text.Json;
using System.Text.Json.Nodes;

namespace YouTrack.DotNet.Generator;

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
            if (target.ValueKind != JsonValueKind.Object || !target.TryGetProperty(name, out target))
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
            if (target is not JsonObject item || !item.TryGetPropertyValue(name, out target))
            {
                return null;
            }
        }

        return target;
    }

    private static string Unescape(string segment) =>
        segment.Replace("~1", "/", StringComparison.Ordinal)
            .Replace("~0", "~", StringComparison.Ordinal);
}