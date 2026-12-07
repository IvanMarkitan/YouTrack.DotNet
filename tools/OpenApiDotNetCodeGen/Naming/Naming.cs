using System.Text;

namespace OpenApiDotNetCodeGen;

internal static class Naming
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
        "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
        "void", "volatile", "while", "record", "required", "init", "with", "yield", "var",
        "dynamic", "nint", "nuint", "when", "and", "or", "not", "await",
    };

    /// <summary>Turns a JSON name into a PascalCase C# identifier.</summary>
    public static string Pascal(string value)
    {
        var builder = new StringBuilder(value.Length);
        var upper = true;
        foreach (var character in value)
        {
            if (!char.IsLetterOrDigit(character))
            {
                upper = true;
                continue;
            }

            builder.Append(upper ? char.ToUpperInvariant(character) : character);
            upper = false;
        }

        if (builder.Length == 0)
        {
            return "Value";
        }

        if (char.IsDigit(builder[0]))
        {
            builder.Insert(0, '_');
        }

        return builder.ToString();
    }

    /// <summary>Turns a JSON name into a camelCase C# parameter name, escaping keywords.</summary>
    public static string Camel(string value)
    {
        var pascal = Pascal(value);
        var camel = char.ToLowerInvariant(pascal[0]) + pascal[1..];
        return Keywords.Contains(camel) ? "@" + camel : camel;
    }

    /// <summary>
    /// Turns a JSON member name into a C# property name. A member whose name carries the extension
    /// prefix loses it, so <c>x-legacy-name</c> reads <c>LegacyName</c> rather than <c>XLegacyName</c>;
    /// the wire name stays in the attribute and the emitter still separates a name that repeats.
    /// </summary>
    public static string Property(string jsonName) =>
        jsonName.Length > 2 && jsonName.StartsWith("x-", StringComparison.Ordinal)
            ? Pascal(jsonName[2..])
            : Pascal(jsonName);

    public static string Xml(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var single = Plain(text);
        return single.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    /// <summary>
    /// A type name as a <c>cref</c> writes one: a generic's angle brackets become braces, because XML
    /// reads them as markup, so <c>IReadOnlyList&lt;T&gt;</c> reaches the compiler as
    /// <c>IReadOnlyList{T}</c>.
    /// </summary>
    public static string Cref(string type) => type.Replace('<', '{').Replace('>', '}');

    /// <summary>
    /// Single-line summary: the document's prose with its markup read away, capped only so an
    /// unbounded paragraph cannot make a doc line unreadable. The cap is well past the longest
    /// description a real document writes, so a summary normally keeps every word.
    /// </summary>
    public static string Summary(string? text, int limit = 480)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        // Cap the plain text: cutting the escaped text can split an entity such as &gt; in half.
        return Xml(Cap(Plain(text), limit));
    }

    /// <summary>
    /// The document's prose without its markup: a paragraph or line break is a space, a link keeps
    /// its label and gains its target in brackets, and any other tag is dropped with its name.
    /// </summary>
    private static string Plain(string text)
    {
        var decoded = DecodeEntities(text);
        var linked = Link.Replace(decoded, static match => $"{match.Groups["label"].Value} ({match.Groups["href"].Value})");
        var untagged = Tag.Replace(linked, " ");
        return string.Join(" ", untagged.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Ends an over-long line at its last sentence inside the limit, or failing that at its last
    /// word, so the text never stops in the middle of a word or an entity.
    /// </summary>
    private static string Cap(string text, int limit)
    {
        if (text.Length <= limit)
        {
            return text;
        }

        var window = text[..limit];
        var sentence = window.LastIndexOfAny(['.', '!', '?']);
        if (sentence >= limit / 2 && (sentence == window.Length - 1 || char.IsWhiteSpace(text[sentence + 1])))
        {
            return window[..(sentence + 1)].TrimEnd();
        }

        var word = window.LastIndexOf(' ');
        return (word > 0 ? window[..word] : window).TrimEnd().TrimEnd(',', ';', ':') + "…";
    }

    private static string DecodeEntities(string text) =>
        text.Replace("&lt;", "<", StringComparison.OrdinalIgnoreCase)
            .Replace("&gt;", ">", StringComparison.OrdinalIgnoreCase)
            .Replace("&quot;", "\"", StringComparison.OrdinalIgnoreCase)
            .Replace("&apos;", "'", StringComparison.OrdinalIgnoreCase)
            .Replace("&#39;", "'", StringComparison.Ordinal)
            .Replace("&nbsp;", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("&amp;", "&", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The prose regexes opt out of the ambient culture: <c>IgnoreCase</c> otherwise folds case with
    /// the culture the process started in, so a run under <c>tr-TR</c> read <c>&lt;I&gt;</c> and
    /// <c>&lt;IMG&gt;</c> as text where an invariant run read tags, and the summary it emitted moved
    /// with the machine.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex Link = new(
        """<a\s[^>]*?href\s*=\s*["'](?<href>[^"']*)["'][^>]*>(?<label>.*?)</a\s*>""",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase |
        System.Text.RegularExpressions.RegexOptions.Singleline |
        System.Text.RegularExpressions.RegexOptions.CultureInvariant |
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// The tags a document writes as markup. An angle-bracketed word outside this list is prose —
    /// a summary such as <c>A &amp; B &lt;sorted&gt;</c> keeps its text — so only these are dropped.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex Tag = new(
        """</?(?:a|abbr|b|blockquote|br|code|control|dd|del|div|dl|dt|em|h[1-6]|hr|i|img|ins|kbd|li|ol|p|pre|q|s|samp|span|strong|sub|sup|table|tbody|td|th|thead|tr|u|ul|var)\b[^>]*>""",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase |
        System.Text.RegularExpressions.RegexOptions.CultureInvariant |
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Escapes a document string for a C# literal. A literal ends at CR, LF and the other
    /// characters C# counts as a new line (U+0085, U+2028, U+2029), so those and the remaining
    /// control characters carry a <c>\uXXXX</c> escape rather than reaching the source raw.
    /// </summary>
    public static string Literal(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(character switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\r' => "\\r",
                '\n' => "\\n",
                '\t' => "\\t",
                _ when char.IsControl(character) || character is '\u2028' or '\u2029' =>
                    $"\\u{(int)character:X4}",
                _ => character.ToString(),
            });
        }

        return builder.ToString();
    }

    /// <summary>True when a naming option supplies one identifier C# can declare as written.</summary>
    internal static bool IsIdentifier(string value)
    {
        var escaped = value.StartsWith('@');
        var name = escaped ? value[1..] : value;
        if (name.Length == 0 || (!escaped && Keywords.Contains(name)))
        {
            return false;
        }

        return (char.IsLetter(name[0]) || name[0] == '_') &&
               name.Skip(1).All(static character => char.IsLetterOrDigit(character) || character == '_');
    }

    /// <summary>True when a naming option supplies a dotted namespace whose every part is an identifier.</summary>
    internal static bool IsNamespace(string value) =>
        value.Split('.').All(IsIdentifier);
}