using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The few runtime calls the generator makes that netstandard2.0 does not carry, answered for both
/// targets in one place: <see cref="OperatingSystem.IsWindows"/>, the trailing-separator trim, the
/// relative path, the SHA-256 hex digest, the ASCII letter test and an overwriting move. The NET
/// build delegates to the runtime, and the analyzer-facing build spells the same behaviour out.
/// </summary>
internal static class Framework
{
    public static bool IsWindows()
    {
#if NETSTANDARD2_0
        return Path.DirectorySeparatorChar == '\\';
#else
        return OperatingSystem.IsWindows();
#endif
    }

    public static string TrimEndingDirectorySeparator(string path)
    {
#if NETSTANDARD2_0
        return path.Length > 1 &&
            (path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar))
            ? path.Substring(0, path.Length - 1)
            : path;
#else
        return Path.TrimEndingDirectorySeparator(path);
#endif
    }

    public static string RelativePath(string relativeTo, string path)
    {
#if NETSTANDARD2_0
        var directory = Path.GetFullPath(relativeTo);
        if (!directory.EndsWith(Path.DirectorySeparatorChar))
        {
            directory += Path.DirectorySeparatorChar;
        }

        var relative = Uri.UnescapeDataString(
            new Uri(directory).MakeRelativeUri(new Uri(Path.GetFullPath(path))).ToString());
        return relative.Replace('/', Path.DirectorySeparatorChar);
#else
        return Path.GetRelativePath(relativeTo, path);
#endif
    }

    public static string Sha256Hex(byte[] bytes)
    {
#if NETSTANDARD2_0
        using var sha = SHA256.Create();
        var digest = sha.ComputeHash(bytes);
        var builder = new StringBuilder(digest.Length * 2);
        foreach (var value in digest)
        {
            builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
#else
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
#endif
    }

    public static bool IsAsciiLetterOrDigit(char value) =>
        value is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    public static void MoveFile(string source, string target, bool overwrite)
    {
#if NETSTANDARD2_0
        if (overwrite && File.Exists(target))
        {
            File.Delete(target);
        }

        File.Move(source, target);
#else
        File.Move(source, target, overwrite);
#endif
    }
}