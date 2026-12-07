#if NETSTANDARD2_0
using System.Text;

namespace System;

/// <summary>
/// The string overloads the NET runtimes carry and netstandard2.0 does not: a char search, a
/// culture-aware search, a culture-aware replacement and a char split that takes options.
/// </summary>
internal static class StringCompatibility
{
    public static bool Contains(this string text, char value) => text.IndexOf(value) >= 0;

    public static bool Contains(this string text, char value, StringComparison comparison) =>
        text.IndexOf(value.ToString(), comparison) >= 0;

    public static bool Contains(this string text, string value, StringComparison comparison) =>
        text.IndexOf(value, comparison) >= 0;

    public static bool StartsWith(this string text, char value) =>
        text.Length > 0 && text[0] == value;

    public static bool EndsWith(this string text, char value) =>
        text.Length > 0 && text[text.Length - 1] == value;

    public static string Replace(
        this string text,
        string oldValue,
        string newValue,
        StringComparison comparison)
    {
        if (oldValue is null)
        {
            throw new ArgumentNullException(nameof(oldValue));
        }

        if (newValue is null)
        {
            throw new ArgumentNullException(nameof(newValue));
        }

        if (oldValue.Length == 0)
        {
            throw new ArgumentException("The value cannot be an empty string.", nameof(oldValue));
        }

        var builder = new StringBuilder(text.Length);
        var start = 0;
        while (true)
        {
            var index = text.IndexOf(oldValue, start, comparison);
            if (index < 0)
            {
                break;
            }

            builder.Append(text, start, index - start).Append(newValue);
            start = index + oldValue.Length;
        }

        return start == 0
            ? text
            : builder.Append(text, start, text.Length - start).ToString();
    }

    public static string[] Split(this string text, char separator, StringSplitOptions options) =>
        text.Split([separator], options);
}
#endif