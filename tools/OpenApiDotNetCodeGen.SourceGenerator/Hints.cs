using System.Text;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// The hint names the generator adds its sources under. Roslyn accepts letters, digits, '.', ',',
/// '-' and '_' in a segment and reads '/' as a folder, so a file's path becomes a hint by keeping
/// those characters and replacing every other one.
/// </summary>
internal static class Hints
{
    /// <summary>The hint a file is added under: its path below the root, in forward slashes.</summary>
    public static string Of(string root, string path)
    {
        var separator = System.IO.Path.DirectorySeparatorChar;
        var prefix = root.EndsWith(separator.ToString(), StringComparison.Ordinal)
            ? root
            : root + separator;
        var relative = path.StartsWith(prefix, StringComparison.Ordinal)
            ? path.Substring(prefix.Length)
            : System.IO.Path.GetFileName(path);

        return string.Join(
            "/",
            relative
                .Replace('\\', '/')
                .Split('/')
                .Where(static segment => segment.Length > 0)
                .Select(Clean));
    }

    /// <summary>One path segment, keeping only the characters a hint accepts.</summary>
    public static string Clean(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(
                char.IsLetterOrDigit(character) || character is '-' or '_' or '.'
                    ? character
                    : '_');
        }

        return builder.ToString();
    }
}