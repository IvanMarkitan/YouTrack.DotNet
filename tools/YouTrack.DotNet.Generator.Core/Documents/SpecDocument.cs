using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace YouTrack.DotNet.Generator;

/// <summary>
/// Reads an OpenAPI document from the representation the specification allows: JSON or YAML.
/// YAML scalars are resolved with the YAML 1.2 core schema, so an unquoted <c>200</c> is a
/// number while a quoted <c>"200"</c> stays a string.
/// </summary>
internal static class SpecDocument
{
    private static readonly Regex IntegerPattern = new(
        @"^[-+]?[0-9]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex HexadecimalPattern = new(
        @"^[-+]?0x[0-9a-fA-F]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex OctalPattern = new(
        @"^[-+]?0o[0-7]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FloatPattern = new(
        @"^[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex OpenApiVersionPattern = new(
        @"^3\.(0|1|2)\.\d+(-.+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The OpenAPI versions the generator reads: 3.0.x, 3.1.x and 3.2.x.</summary>
    public static bool IsSupportedVersion(string version) => OpenApiVersionPattern.IsMatch(version);

    /// <summary>The dialect family of a supported version, or <see langword="null"/>.</summary>
    public static string? Dialect(JsonObject document) =>
        document["openapi"] is JsonValue value &&
        value.TryGetValue<string>(out var version) &&
        IsSupportedVersion(version)
            ? version[..3]
            : null;

    public static JsonObject Load(string path) => Parse(File.ReadAllText(path));

    public static JsonObject Parse(string text)
    {
        text = text.TrimStart('\uFEFF');

        var start = text.AsSpan().TrimStart();
        Exception? jsonError = null;
        if (start.Length > 0 && (start[0] == '{' || start[0] == '['))
        {
            try
            {
                return ParseJson(text);
            }
            catch (JsonException exception)
            {
                jsonError = exception;
            }
        }

        try
        {
            return ParseYaml(text);
        }
        catch (Exception exception) when (exception is YamlException or InvalidOperationException)
        {
            throw new InvalidOperationException(
                jsonError is null
                    ? $"the document is not valid YAML: {exception.Message}"
                    : $"the document is neither valid JSON nor valid YAML: {jsonError.Message}; " +
                      $"YAML: {exception.Message}",
                exception);
        }
    }

    private static JsonObject ParseJson(string text) =>
        JsonNode.Parse(text) as JsonObject
        ?? throw new InvalidOperationException("the document is not a JSON object.");

    private static JsonObject ParseYaml(string text)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(text));

        if (stream.Documents.Count != 1)
        {
            throw new InvalidOperationException(
                stream.Documents.Count == 0
                    ? "the document is empty."
                    : $"the document has {stream.Documents.Count} YAML documents; OpenAPI expects one.");
        }

        return Convert(stream.Documents[0].RootNode) as JsonObject
            ?? throw new InvalidOperationException("the YAML document is not a mapping.");
    }

    private static JsonNode? Convert(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode mapping:
                var result = new JsonObject();
                foreach (var (key, value) in mapping.Children)
                {
                    if (key is not YamlScalarNode scalarKey)
                    {
                        throw new InvalidOperationException("a YAML mapping key is not a scalar.");
                    }

                    var name = scalarKey.Value ?? string.Empty;
                    if (result.ContainsKey(name))
                    {
                        throw new InvalidOperationException($"duplicate mapping key '{name}'.");
                    }

                    result[name] = Convert(value);
                }

                return result;
            case YamlSequenceNode sequence:
                var array = new JsonArray();
                foreach (var item in sequence.Children)
                {
                    array.Add(Convert(item));
                }

                return array;
            case YamlScalarNode scalar:
                return Scalar(scalar);
            default:
                throw new InvalidOperationException(
                    $"YAML node '{node.GetType().Name}' is not supported.");
        }
    }

    private static JsonNode? Scalar(YamlScalarNode scalar)
    {
        var value = scalar.Value ?? string.Empty;
        switch (ExplicitTag(scalar.Tag))
        {
            case "str":
                return JsonValue.Create(value);
            case "null":
                return null;
            case "bool":
                return bool.TryParse(value, out var flag)
                    ? JsonValue.Create(flag)
                    : JsonValue.Create(value);
            case "int":
                return TryInteger(value, out var taggedInteger)
                    ? JsonValue.Create(taggedInteger)
                    : JsonValue.Create(value);
            case "float":
                return TryFloat(value, out var taggedReal)
                    ? JsonValue.Create(taggedReal)
                    : JsonValue.Create(value);
        }

        if (scalar.Style != ScalarStyle.Plain)
        {
            return JsonValue.Create(value);
        }

        if (value.Length == 0 || value == "~" ||
            value.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (value is "true" or "True" or "TRUE")
        {
            return JsonValue.Create(true);
        }

        if (value is "false" or "False" or "FALSE")
        {
            return JsonValue.Create(false);
        }

        if (TryInteger(value, out var integer))
        {
            return JsonValue.Create(integer);
        }

        if (TryFloat(value, out var real))
        {
            return JsonValue.Create(real);
        }

        return JsonValue.Create(value);
    }

    /// <summary>The core tag name after <c>tag:yaml.org,2002:</c>, or <see langword="null"/>.</summary>
    private static string? ExplicitTag(TagName tag)
    {
        const string prefix = "tag:yaml.org,2002:";
        var text = tag.ToString();
        return text.StartsWith(prefix, StringComparison.Ordinal)
            ? text[prefix.Length..]
            : null;
    }

    private static bool TryInteger(string value, out long result)
    {
        result = 0;

        if (HexadecimalPattern.IsMatch(value))
        {
            var sign = value[0] == '-' ? -1 : 1;
            var digits = value.TrimStart('+', '-')[2..];
            if (long.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hexadecimal))
            {
                result = sign * hexadecimal;
                return true;
            }

            return false;
        }

        if (OctalPattern.IsMatch(value))
        {
            var sign = value[0] == '-' ? -1 : 1;
            var digits = value.TrimStart('+', '-')[2..];
            try
            {
                result = sign * System.Convert.ToInt64(digits, 8);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        if (IntegerPattern.IsMatch(value) &&
            long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result))
        {
            return true;
        }

        result = 0;
        return false;
    }

    private static bool TryFloat(string value, out double result)
    {
        if (FloatPattern.IsMatch(value) &&
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result))
        {
            return true;
        }

        result = 0;
        return false;
    }
}