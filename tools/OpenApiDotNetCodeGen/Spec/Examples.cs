using System.Text.Json;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Reads the example a parameter, a media type or a schema writes, as one line of text for the
/// generated documentation. A position writes either the 3.0 <c>example</c> — any JSON value — or the
/// <c>examples</c> map beside it, whose entries are Example Objects and may reach a shared one
/// through <c>$ref</c> into <c>components.examples</c>.
/// </summary>
internal static class Examples
{
    /// <summary>How much of an example a doc line keeps.</summary>
    private const int Limit = 240;

    /// <summary>
    /// The first example the position writes, or <see langword="null"/> when it writes none. An
    /// entry that carries only <c>externalValue</c> names a document this run does not hold, so it is
    /// left out rather than half-read.
    /// </summary>
    public static string? Of(JsonElement owner, JsonElement root)
    {
        if (owner.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (owner.TryGetProperty("example", out var example) &&
            example.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
        {
            return Render(example);
        }

        if (!owner.TryGetProperty("examples", out var examples) ||
            examples.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var entry in examples.EnumerateObject())
        {
            var target = entry.Value;
            if (target.ValueKind == JsonValueKind.Object &&
                target.TryGetProperty("$ref", out var reference) &&
                reference.ValueKind == JsonValueKind.String &&
                JsonPointers.Resolve(root, reference.GetString()!) is { } resolved)
            {
                target = resolved;
            }

            if (target.ValueKind == JsonValueKind.Object &&
                target.TryGetProperty("value", out var value) &&
                value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            {
                return Render(value);
            }
        }

        return null;
    }

    /// <summary>
    /// The sentence a doc line carries for <paramref name="example"/>, or <see langword="null"/>
    /// when the position writes none. The example is data rather than prose, so it keeps its own
    /// characters and is escaped for XML as written.
    /// </summary>
    public static string? Sentence(string? example) =>
        example is null ? null : $"For example: <c>{example}</c>.";

    /// <summary>
    /// The value as one line of JSON, capped so an example of a whole payload cannot make a doc
    /// line unreadable.
    /// </summary>
    private static string Render(JsonElement value)
    {
        var text = value.GetRawText();
        if (text.Length > Limit)
        {
            text = text[..Limit] + "…";
        }

        return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}