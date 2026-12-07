using System.Text;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The licence a document's <c>info.license</c> states as an SPDX expression, read so a scaffold can
/// fill <c>PackageLicenseExpression</c> from the document rather than asking the author again.
/// </summary>
internal static class SpecLicense
{
    /// <summary>
    /// The SPDX expression the document's licence states, or null when it states none this can
    /// write. A 3.1 document names its licence in <c>identifier</c> and a 3.0 one in <c>name</c>, so
    /// the identifier is read first and the name stands in for it; either is taken only when it is
    /// an expression, which leaves a human name such as <c>Apache License 2.0</c> and a
    /// <c>url</c> alone writing nothing.
    /// </summary>
    public static string? Expression(JsonObject? document)
    {
        if (document?["info"] is not JsonObject info || info["license"] is not JsonObject license)
        {
            return null;
        }

        foreach (var keyword in new[] { "identifier", "name" })
        {
            if (Text(license[keyword]) is { } text && IsExpression(text))
            {
                return text;
            }
        }

        return null;
    }

    /// <summary>The string a node holds, trimmed, or null when it holds anything else.</summary>
    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && text.Trim() is { Length: > 0 } trimmed
            ? trimmed
            : null;

    /// <summary>
    /// Whether <paramref name="text"/> is an SPDX expression: licence ids joined by <c>AND</c>,
    /// <c>OR</c> and <c>WITH</c>, grouped by parentheses. An id is one token of letters, digits and
    /// the punctuation ids carry — <c>MIT</c>, <c>Apache-2.0</c>, <c>GPL-2.0+</c> — so a name written
    /// as words is not one.
    /// </summary>
    private static bool IsExpression(string text)
    {
        var tokens = Tokens(text);
        return tokens.Count > 0 && ReadOr(tokens, 0) == tokens.Count;
    }

    /// <summary>The words and parentheses of an expression, in order.</summary>
    private static List<string> Tokens(string text)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var letter in text)
        {
            if (!char.IsWhiteSpace(letter) && letter is not ('(' or ')'))
            {
                current.Append(letter);
                continue;
            }

            if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }

            if (letter is '(' or ')')
            {
                tokens.Add(letter.ToString());
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    /// <summary>
    /// An expression joined by <c>OR</c>, the loosest operator, answering the index after it or null
    /// when the tokens there are no expression.
    /// </summary>
    private static int? ReadOr(List<string> tokens, int index)
    {
        var end = ReadAnd(tokens, index);
        while (end is { } at && at < tokens.Count && tokens[at] == "OR")
        {
            end = ReadAnd(tokens, at + 1);
        }

        return end;
    }

    /// <summary>An expression joined by <c>AND</c>, which binds tighter than <c>OR</c>.</summary>
    private static int? ReadAnd(List<string> tokens, int index)
    {
        var end = ReadTerm(tokens, index);
        while (end is { } at && at < tokens.Count && tokens[at] == "AND")
        {
            end = ReadTerm(tokens, at + 1);
        }

        return end;
    }

    /// <summary>One term, optionally naming the exception it is used under with <c>WITH</c>.</summary>
    private static int? ReadTerm(List<string> tokens, int index)
    {
        if (ReadPrimary(tokens, index) is not { } end)
        {
            return null;
        }

        if (end >= tokens.Count || tokens[end] != "WITH")
        {
            return end;
        }

        return end + 1 < tokens.Count && IsId(tokens[end + 1]) ? end + 2 : null;
    }

    /// <summary>One id, or a parenthesised expression.</summary>
    private static int? ReadPrimary(List<string> tokens, int index)
    {
        if (index >= tokens.Count)
        {
            return null;
        }

        if (tokens[index] == "(")
        {
            return ReadOr(tokens, index + 1) is { } end && end < tokens.Count && tokens[end] == ")"
                ? end + 1
                : null;
        }

        return IsId(tokens[index]) ? index + 1 : null;
    }

    /// <summary>Whether a token is a licence id rather than an operator or a word of prose.</summary>
    private static bool IsId(string token) =>
        token.Length > 0 && token.All(static letter =>
            (letter >= 'a' && letter <= 'z') ||
            (letter >= 'A' && letter <= 'Z') ||
            (letter >= '0' && letter <= '9') ||
            letter is '.' or '-' or '+' or ':' or '_');
}