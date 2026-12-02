using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YouTrack.DotNet.Generator;

/// <summary>Writes a document the way <c>tools/patch_openapi.py</c> serializes it.</summary>
internal static class SpecDocumentWriter
{
    /// <summary>Renders two-space indented JSON with a trailing newline and optional CRLF.</summary>
    internal static string Render(JsonNode document, bool crlf)
    {
        var builder = new StringBuilder();
        WriteNode(builder, document, 0);
        builder.Append('\n');
        return crlf ? builder.Replace("\n", "\r\n").ToString() : builder.ToString();
    }

    private static void WriteNode(StringBuilder builder, JsonNode? node, int depth)
    {
        switch (node)
        {
            case null:
                builder.Append("null");
                return;
            case JsonObject item:
                WriteObject(builder, item, depth);
                return;
            case JsonArray array:
                WriteArray(builder, array, depth);
                return;
            case JsonValue value:
                WriteValue(builder, value);
                return;
        }
    }

    private static void WriteObject(StringBuilder builder, JsonObject item, int depth)
    {
        if (item.Count == 0)
        {
            builder.Append("{}");
            return;
        }

        builder.Append("{\n");
        var index = 0;
        foreach (var (key, value) in item)
        {
            Indent(builder, depth + 1);
            WriteString(builder, key);
            builder.Append(": ");
            WriteNode(builder, value, depth + 1);
            if (++index < item.Count)
            {
                builder.Append(',');
            }

            builder.Append('\n');
        }

        Indent(builder, depth);
        builder.Append('}');
    }

    private static void WriteArray(StringBuilder builder, JsonArray array, int depth)
    {
        if (array.Count == 0)
        {
            builder.Append("[]");
            return;
        }

        builder.Append("[\n");
        for (var index = 0; index < array.Count; index++)
        {
            Indent(builder, depth + 1);
            WriteNode(builder, array[index], depth + 1);
            if (index + 1 < array.Count)
            {
                builder.Append(',');
            }

            builder.Append('\n');
        }

        Indent(builder, depth);
        builder.Append(']');
    }

    private static void WriteValue(StringBuilder builder, JsonValue value)
    {
        switch (value.GetValueKind())
        {
            case JsonValueKind.String:
                WriteString(builder, value.GetValue<string>());
                return;
            case JsonValueKind.Number:
                builder.Append(value.TryGetValue<JsonElement>(out var element)
                    ? element.GetRawText()
                    : value.ToJsonString());
                return;
            case JsonValueKind.True:
                builder.Append("true");
                return;
            case JsonValueKind.False:
                builder.Append("false");
                return;
            default:
                builder.Append("null");
                return;
        }
    }

    private static void WriteString(StringBuilder builder, string text)
    {
        builder.Append('"');
        foreach (var character in text)
        {
            switch (character)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (character < ' ')
                    {
                        builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        builder.Append('"');
    }

    private static void Indent(StringBuilder builder, int depth) =>
        builder.Append(' ', depth * 2);
}