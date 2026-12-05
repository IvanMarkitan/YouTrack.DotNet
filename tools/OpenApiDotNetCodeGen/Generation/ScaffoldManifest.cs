using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The record a scaffolded run leaves beside its solution: every project file it writes, with the
/// hash of the bytes it wrote. A later run deletes a file it no longer writes only while the bytes
/// still match, so a hand edit makes the file the author's and it is never removed.
/// </summary>
internal static class ScaffoldManifest
{
    /// <summary>The tail that turns <c>Acme.slnx</c> into <c>Acme.apigen.manifest.json</c>.</summary>
    public const string Suffix = ".apigen.manifest.json";

    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    /// <summary>How two recorded paths compare; Windows folds case, every other platform does not.</summary>
    public static StringComparer PathComparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>The manifest a scaffolded run keeps beside <paramref name="solutionFile"/>.</summary>
    public static string PathFor(string solutionFile) =>
        solutionFile[..^Path.GetExtension(solutionFile).Length] + Suffix;

    /// <summary>The manifest's own spelling of a path: relative to it, with forward slashes.</summary>
    public static string Relative(string manifestPath, string path) =>
        Path.GetRelativePath(Path.GetDirectoryName(manifestPath)!, path).Replace('\\', '/');

    public static string HashOf(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>
    /// Prunes what a previous run wrote and this one does not, records what this one owns, and
    /// rewrites the manifest. A file whose bytes no longer match the recorded hash is kept and named
    /// in a warning, because the author changed it. A produced file this run neither wrote nor
    /// adopted keeps its earlier entry while its bytes still match, so a template that drifts (the
    /// copyright year, say) does not silently give up ownership.
    /// </summary>
    /// <param name="manifestPath">The manifest beside the run's solution.</param>
    /// <param name="produced">Every scaffold path the run targets, relative to the manifest.</param>
    /// <param name="owned">The hashes of the files this run wrote or found unchanged, by relative path.</param>
    /// <param name="warnings">Collects a stale-file warning per kept edit and a readable failure.</param>
    /// <returns>The relative paths deleted, in manifest order.</returns>
    public static IReadOnlyList<string> Sync(
        string manifestPath,
        IReadOnlyList<string> produced,
        IReadOnlyDictionary<string, string> owned,
        List<string> warnings)
    {
        var previous = Read(manifestPath, warnings);
        var root = Path.GetDirectoryName(manifestPath)!;
        var producedPaths = new HashSet<string>(produced, PathComparer);
        var removed = new List<string>();

        foreach (var (relative, recorded) in previous)
        {
            if (producedPaths.Contains(relative))
            {
                continue;
            }

            var file = Path.Combine(root, relative);
            if (!File.Exists(file))
            {
                continue;
            }

            if (!PathComparer.Equals(HashOf(File.ReadAllBytes(file)), recorded))
            {
                warnings.Add($"stale scaffold file '{relative}' was edited and is left alone.");
                continue;
            }

            try
            {
                File.Delete(file);
                removed.Add(relative);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"could not remove the stale scaffold file '{relative}': {exception.Message}");
            }
        }

        var entries = new List<(string Path, string Sha256)>();
        foreach (var relative in produced)
        {
            if (owned.TryGetValue(relative, out var hash))
            {
                entries.Add((relative, hash));
                continue;
            }

            var file = Path.Combine(root, relative);
            if (previous.TryGetValue(relative, out var recorded) &&
                File.Exists(file) &&
                PathComparer.Equals(HashOf(File.ReadAllBytes(file)), recorded))
            {
                entries.Add((relative, recorded));
            }
        }

        Write(manifestPath, entries);
        return removed;
    }

    /// <summary>
    /// The entries a previous run recorded, or none when the file is missing. A file that cannot be
    /// read is reported and treated as empty: the run then writes a fresh manifest instead of
    /// failing, and it deletes nothing because it trusts no recorded hash.
    /// </summary>
    private static Dictionary<string, string> Read(string manifestPath, List<string> warnings)
    {
        var entries = new Dictionary<string, string>(PathComparer);
        if (!File.Exists(manifestPath))
        {
            return entries;
        }

        try
        {
            var document = JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject ??
                throw new FormatException("the document is not an object");
            if (document["files"] is not JsonArray files)
            {
                throw new FormatException("no 'files' array");
            }

            foreach (var node in files)
            {
                if (node is JsonObject file &&
                    file["path"]?.GetValue<string>() is { Length: > 0 } relative &&
                    file["sha256"]?.GetValue<string>() is { Length: > 0 } hash)
                {
                    entries[relative] = hash;
                }
            }
        }
        catch (Exception exception)
            when (exception is JsonException or FormatException or InvalidOperationException)
        {
            warnings.Add(
                $"manifest: '{manifestPath}' could not be read ({exception.Message}); " +
                "no stale scaffold file was removed.");
            entries.Clear();
        }

        return entries;
    }

    /// <summary>
    /// Writes the manifest the way every generated file is written: sorted, two-space indented, CRLF
    /// and BOM-free, so a rerun leaves it byte-identical.
    /// </summary>
    private static void Write(string manifestPath, IEnumerable<(string Path, string Sha256)> entries)
    {
        var files = new JsonArray();
        foreach (var (path, hash) in entries.OrderBy(static entry => entry.Path, PathComparer))
        {
            files.Add(new JsonObject
            {
                ["path"] = path,
                ["sha256"] = hash,
            });
        }

        var document = new JsonObject
        {
            ["version"] = FormatVersion,
            ["files"] = files,
        };
        var text = document.ToJsonString(Format)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n", "\r\n", StringComparison.Ordinal);

        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        File.WriteAllText(manifestPath, text + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}