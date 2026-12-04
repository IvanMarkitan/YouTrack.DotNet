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

        var single = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return single.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    /// <summary>Single-line summary capped so generated documents stay readable.</summary>
    public static string Summary(string? text, int limit = 240)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        // Cap the plain text: cutting the escaped text can split an entity such as &gt; in half.
        var single = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var capped = single.Length <= limit ? single : single[..limit].TrimEnd() + "...";
        return Xml(capped);
    }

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