using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace OpenApiDotNetCodeGen;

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
        VersionText(document["openapi"]) is { } version && IsSupportedVersion(version)
            ? version[..3]
            : null;

    /// <summary>
    /// The dialect a document declares in <c>jsonSchemaDialect</c>, or <see langword="null"/> when it
    /// declares none or declares one that is not a string. 3.0 has no such keyword, so a 3.0 document
    /// answers with whatever it wrote there — the lint reports a value it does not implement.
    /// </summary>
    public static string? SchemaDialect(JsonObject document) =>
        document["jsonSchemaDialect"] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text.Trim()
            : null;

    /// <summary>
    /// The dialects whose vocabulary the loader implements: JSON Schema 2020-12 itself and the two
    /// OpenAPI base dialects built on it. A trailing <c>#</c> names the same schema as the URI alone,
    /// and a scheme and host are case-insensitive.
    /// </summary>
    public static bool ImplementsSchemaDialect(string dialect) =>
        ImplementedSchemaDialects.Contains(WithoutFragment(dialect));

    private static readonly HashSet<string> ImplementedSchemaDialects =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "https://json-schema.org/draft/2020-12/schema",
            "https://spec.openapis.org/oas/3.1/dialect/base",
            "https://spec.openapis.org/oas/3.2/dialect/2025-09-17",
        };

    private static string WithoutFragment(string dialect)
    {
        var trimmed = dialect.Trim();
        return trimmed.EndsWith("#", StringComparison.Ordinal)
            ? trimmed.Substring(0, trimmed.Length - 1)
            : trimmed;
    }

    /// <summary>
    /// The version a document writes, read from a string or a number. YAML types
    /// <c>openapi: 3.1</c> and <c>swagger: 2.0</c> as floats, and the number's text is what the
    /// message about an unsupported or absent version has to name.
    /// </summary>
    public static string? VersionText(JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return null;
        }

        if (value.TryGetValue<string>(out var text))
        {
            return text;
        }

        // A parsed document keeps the number as it was written, so `2.0` and `3.0` keep their
        // decimal; a YAML value made in code carries only the double, which is spelled back with one.
        if (value.TryGetValue<JsonElement>(out var element) &&
            element.ValueKind == JsonValueKind.Number)
        {
            return element.GetRawText();
        }

        if (value.TryGetValue<double>(out var real))
        {
            return real.ToString("0.0###############", CultureInfo.InvariantCulture);
        }

        return value.TryGetValue<long>(out var integer)
            ? integer.ToString(CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// Reads the document at <paramref name="path"/>. A document that cannot be read is a failure
    /// rather than an exception, so the caller decides what it is worth.
    /// </summary>
    public static Result<JsonObject, DocumentFailure> Load(string path) =>
        TryParse(File.ReadAllText(path));

    /// <summary>
    /// Reads a document the caller believes is valid — a fixture, or the text a run just wrote — and
    /// throws when it is not. Text that comes from outside is read with <see cref="TryParse"/>.
    /// </summary>
    public static JsonObject Parse(string text) => TryParse(text).Value;

    /// <summary>Reads a document from JSON or YAML, or reports why it cannot be read.</summary>
    public static Result<JsonObject, DocumentFailure> TryParse(string text)
    {
        text = text.TrimStart('\uFEFF');

        var start = text.AsSpan().TrimStart();
        JsonException? jsonError = null;
        if (start.Length > 0 && (start[0] == '{' || start[0] == '['))
        {
            try
            {
                return JsonNode.Parse(text) is JsonObject parsed
                    ? Result<JsonObject, DocumentFailure>.Ok(parsed)
                    : Result<JsonObject, DocumentFailure>.Fail(new DocumentFailure.NotJsonObject());
            }
            catch (JsonException exception)
            {
                jsonError = exception;
            }
        }

        return ParseYaml(text, jsonError?.Message);
    }

    private static Result<JsonObject, DocumentFailure> ParseYaml(string text, string? jsonMessage)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException exception)
        {
            var where = exception.Start.Line > 0
                ? $" at line {exception.Start.Line}, column {exception.Start.Column}"
                : string.Empty;
            return Result<JsonObject, DocumentFailure>.Fail(
                new DocumentFailure.NotYaml(where, exception.Message, jsonMessage));
        }

        if (stream.Documents.Count != 1)
        {
            DocumentFailure inner = stream.Documents.Count == 0
                ? new DocumentFailure.Empty()
                : new DocumentFailure.ManyDocuments(stream.Documents.Count);
            return Unreadable(inner, jsonMessage);
        }

        var converted = Convert(stream.Documents[0].RootNode);
        if (converted.Failed)
        {
            return Unreadable(converted.Failure!, jsonMessage);
        }

        return converted.Value is JsonObject mapping
            ? Result<JsonObject, DocumentFailure>.Ok(mapping)
            : Unreadable(new DocumentFailure.NotMapping(), jsonMessage);
    }

    /// <summary>
    /// A failure inside the YAML half, reported the way the run has always reported one: the reader's
    /// complaint, plus the JSON parser's when the text also looked like JSON.
    /// </summary>
    private static Result<JsonObject, DocumentFailure> Unreadable(
        DocumentFailure failure,
        string? jsonMessage) =>
        Result<JsonObject, DocumentFailure>.Fail(
            new DocumentFailure.NotYaml(string.Empty, failure.Message, jsonMessage));

    private static Result<JsonNode?, DocumentFailure> Convert(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode mapping:
                var result = new JsonObject();
                foreach (var (key, value) in mapping.Children)
                {
                    if (key is not YamlScalarNode scalarKey)
                    {
                        return Failed(new DocumentFailure.NonScalarKey());
                    }

                    var name = scalarKey.Value ?? string.Empty;
                    if (result.ContainsKey(name))
                    {
                        return Failed(new DocumentFailure.DuplicateKey(name));
                    }

                    var converted = Convert(value);
                    if (converted.Failed)
                    {
                        return Failed(converted.Failure!);
                    }

                    result[name] = converted.Value;
                }

                return Converted(result);
            case YamlSequenceNode sequence:
                var array = new JsonArray();
                foreach (var item in sequence.Children)
                {
                    var converted = Convert(item);
                    if (converted.Failed)
                    {
                        return Failed(converted.Failure!);
                    }

                    array.Add(converted.Value);
                }

                return Converted(array);
            case YamlScalarNode scalar:
                return Scalar(scalar);
            default:
                return Failed(new DocumentFailure.UnsupportedNode(node.GetType().Name));
        }
    }

    private static Result<JsonNode?, DocumentFailure> Converted(JsonNode? value) =>
        Result<JsonNode?, DocumentFailure>.Ok(value);

    private static Result<JsonNode?, DocumentFailure> Failed(DocumentFailure failure) =>
        Result<JsonNode?, DocumentFailure>.Fail(failure);

    private static Result<JsonNode?, DocumentFailure> Scalar(YamlScalarNode scalar)
    {
        var value = scalar.Value ?? string.Empty;
        switch (ExplicitTag(scalar.Tag))
        {
            case "str":
                return Converted(JsonValue.Create(value));
            case "null":
                return IsNull(value)
                    ? Converted(null)
                    : Failed(new DocumentFailure.InvalidTag("null", value));
            case "bool":
                return value switch
                {
                    "true" or "True" or "TRUE" => Converted(JsonValue.Create(true)),
                    "false" or "False" or "FALSE" => Converted(JsonValue.Create(false)),
                    _ => Failed(new DocumentFailure.InvalidTag("bool", value)),
                };
            case "int":
                return Integer(value) is { } taggedInteger
                    ? Converted(JsonValue.Create(taggedInteger))
                    : Failed(new DocumentFailure.InvalidTag("int", value));
            case "float":
                return Float(value) is { } taggedReal
                    ? Converted(JsonValue.Create(taggedReal))
                    : Failed(new DocumentFailure.InvalidTag("float", value));
        }

        if (scalar.Style != ScalarStyle.Plain)
        {
            return Converted(JsonValue.Create(value));
        }

        if (IsNull(value))
        {
            return Converted(null);
        }

        if (value is "true" or "True" or "TRUE")
        {
            return Converted(JsonValue.Create(true));
        }

        if (value is "false" or "False" or "FALSE")
        {
            return Converted(JsonValue.Create(false));
        }

        if (Integer(value) is { } integer)
        {
            return Converted(JsonValue.Create(integer));
        }

        if (Float(value) is { } real)
        {
            return Converted(JsonValue.Create(real));
        }

        // The core schema also types .inf and .nan as floats, but a JSON node cannot carry a
        // non-finite number, so those tokens stay the strings they were written as.
        return Converted(JsonValue.Create(value));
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

    /// <summary>The YAML 1.2 core <c>null</c>: the empty scalar, <c>~</c> or one of the three spellings.</summary>
    private static bool IsNull(string value) =>
        value.Length == 0 ||
        value == "~" ||
        value is "null" or "Null" or "NULL";

    /// <summary>The integer a YAML 1.2 core scalar spells, or <see langword="null"/> when it is not one.</summary>
    private static long? Integer(string value)
    {
        if (HexadecimalPattern.IsMatch(value))
        {
            var sign = value[0] == '-' ? -1 : 1;
            var digits = value.TrimStart('+', '-')[2..];
            return long.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hexadecimal)
                ? sign * hexadecimal
                : null;
        }

        if (OctalPattern.IsMatch(value))
        {
            var sign = value[0] == '-' ? -1 : 1;
            var digits = value.TrimStart('+', '-')[2..];
            try
            {
                return sign * System.Convert.ToInt64(digits, 8);
            }
            catch (FormatException)
            {
                return null;
            }
            catch (OverflowException)
            {
                return null;
            }
        }

        return IntegerPattern.IsMatch(value) &&
            long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : null;
    }

    /// <summary>The real a YAML 1.2 core scalar spells, or <see langword="null"/> when it is not one.</summary>
    private static double? Float(string value) =>
        FloatPattern.IsMatch(value) &&
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
}