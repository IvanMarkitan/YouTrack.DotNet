using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The record a run leaves beside its solution: every scaffold file it owns and every generated file
/// it wrote, each with the hash of its bytes. A later run deletes a stale file only while the bytes
/// still match, so a hand edit makes the file the author's and it is never removed.
/// </summary>
internal static class OutputManifest
{
    /// <summary>The tail that turns <c>Acme.slnx</c> into <c>Acme.apigen.manifest.json</c>.</summary>
    public const string Suffix = ".apigen.manifest.json";

    private const int FormatVersion = 2;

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
    /// Prunes what a previous run wrote and this one does not, records what this one wrote, and
    /// rewrites the manifest. A file whose bytes no longer match the recorded hash is kept and named
    /// in a warning, because the author changed it. With <paramref name="clean"/> off nothing is
    /// deleted, but the record is still rewritten and keeps the stale entries it cannot yet remove,
    /// so a later clean run still knows about them.
    /// </summary>
    /// <param name="manifestPath">The manifest beside the run's solution.</param>
    /// <param name="produced">Every scaffold path the run targets, relative to the manifest.</param>
    /// <param name="owned">The hashes of the scaffold files this run wrote or found unchanged.</param>
    /// <param name="generated">Every file the emitted trees hold now, relative to the manifest.</param>
    /// <param name="clean">Whether stale files are deleted; false records only.</param>
    /// <param name="warnings">Collects a stale-file warning per kept edit and a readable failure.</param>
    /// <returns>The scaffold and generated paths deleted, in manifest order.</returns>
    public static (IReadOnlyList<string> Scaffold, IReadOnlyList<string> Generated) Sync(
        string manifestPath,
        IReadOnlyList<string> produced,
        IReadOnlyDictionary<string, string> owned,
        IReadOnlyList<string> generated,
        bool clean,
        List<string> warnings)
    {
        var (previousScaffold, previousGenerated) = Read(manifestPath, warnings);
        var root = Path.GetDirectoryName(manifestPath)!;

        var removedScaffold = clean
            ? Prune(previousScaffold, produced, root, "scaffold", warnings)
            : [];
        var removedGenerated = clean
            ? Prune(previousGenerated, generated, root, "generated", warnings)
            : [];

        // A produced file this run neither wrote nor adopted keeps its earlier entry while its bytes
        // still match, so a template that drifts (the copyright year, say) does not give up ownership.
        var scaffoldEntries = new List<(string Path, string Sha256)>();
        foreach (var relative in produced)
        {
            if (owned.TryGetValue(relative, out var hash))
            {
                scaffoldEntries.Add((relative, hash));
                continue;
            }

            var file = Path.Combine(root, relative);
            if (previousScaffold.TryGetValue(relative, out var recorded) &&
                File.Exists(file) &&
                PathComparer.Equals(HashOf(File.ReadAllBytes(file)), recorded))
            {
                scaffoldEntries.Add((relative, recorded));
            }
        }

        var generatedEntries = new List<(string Path, string Sha256)>();
        foreach (var relative in generated)
        {
            var file = Path.Combine(root, relative);
            if (File.Exists(file))
            {
                generatedEntries.Add((relative, HashOf(File.ReadAllBytes(file))));
            }
        }

        if (!clean)
        {
            Carry(previousScaffold, produced, root, scaffoldEntries);
            Carry(previousGenerated, generated, root, generatedEntries);
        }

        Write(manifestPath, scaffoldEntries, generatedEntries);
        return (removedScaffold, removedGenerated);
    }

    /// <summary>Deletes the recorded paths a run no longer produces while their bytes still match.</summary>
    private static List<string> Prune(
        Dictionary<string, string> previous,
        IReadOnlyList<string> produced,
        string root,
        string kind,
        List<string> warnings)
    {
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
                warnings.Add($"stale {kind} file '{relative}' was edited and is left alone.");
                continue;
            }

            try
            {
                File.Delete(file);
                removed.Add(relative);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"could not remove the stale {kind} file '{relative}': {exception.Message}");
            }
        }

        return removed;
    }

    /// <summary>
    /// Keeps a recorded path this run did not produce and did not delete, while its bytes still match,
    /// so a later clean run still knows about it.
    /// </summary>
    private static void Carry(
        Dictionary<string, string> previous,
        IReadOnlyList<string> current,
        string root,
        List<(string Path, string Sha256)> entries)
    {
        var currentPaths = new HashSet<string>(current, PathComparer);
        var recordedPaths = new HashSet<string>(
            entries.Select(static entry => entry.Path),
            PathComparer);

        foreach (var (relative, recorded) in previous)
        {
            if (currentPaths.Contains(relative) || recordedPaths.Contains(relative))
            {
                continue;
            }

            var file = Path.Combine(root, relative);
            if (File.Exists(file) && PathComparer.Equals(HashOf(File.ReadAllBytes(file)), recorded))
            {
                entries.Add((relative, recorded));
            }
        }
    }

    /// <summary>
    /// The entries a previous run recorded, or none when the file is missing. Version 1 kept one
    /// <c>files</c> array of scaffold entries; it is read as the scaffold half. A file that cannot be
    /// read is reported and treated as empty: the run then writes a fresh manifest and deletes nothing.
    /// </summary>
    private static (Dictionary<string, string> Scaffold, Dictionary<string, string> Generated) Read(
        string manifestPath,
        List<string> warnings)
    {
        var scaffold = new Dictionary<string, string>(PathComparer);
        var generated = new Dictionary<string, string>(PathComparer);
        if (!File.Exists(manifestPath))
        {
            return (scaffold, generated);
        }

        try
        {
            var document = JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject ??
                throw new FormatException("the document is not an object");

            var found = false;
            if (document["scaffold"] is JsonArray owned)
            {
                Fill(owned, scaffold);
                found = true;
            }
            else if (document["files"] is JsonArray legacy)
            {
                Fill(legacy, scaffold);
                found = true;
            }

            if (document["generated"] is JsonArray emitted)
            {
                Fill(emitted, generated);
                found = true;
            }

            if (!found)
            {
                throw new FormatException("no 'scaffold', 'files' or 'generated' array");
            }
        }
        catch (Exception exception)
            when (exception is JsonException or FormatException or InvalidOperationException)
        {
            warnings.Add(
                $"manifest: '{manifestPath}' could not be read ({exception.Message}); " +
                "no stale file was removed.");
            scaffold.Clear();
            generated.Clear();
        }

        return (scaffold, generated);
    }

    private static void Fill(JsonArray array, Dictionary<string, string> entries)
    {
        foreach (var node in array)
        {
            if (node is JsonObject file &&
                file["path"]?.GetValue<string>() is { Length: > 0 } relative &&
                file["sha256"]?.GetValue<string>() is { Length: > 0 } hash)
            {
                entries[relative] = hash;
            }
        }
    }

    /// <summary>
    /// Writes the manifest the way every generated file is written: sorted, two-space indented, CRLF
    /// and BOM-free, so a rerun leaves it byte-identical.
    /// </summary>
    private static void Write(
        string manifestPath,
        IEnumerable<(string Path, string Sha256)> scaffold,
        IEnumerable<(string Path, string Sha256)> generated)
    {
        var document = new JsonObject
        {
            ["version"] = FormatVersion,
            ["scaffold"] = Array(scaffold),
            ["generated"] = Array(generated),
        };
        var text = document.ToJsonString(Format)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n", "\r\n", StringComparison.Ordinal);

        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        File.WriteAllText(manifestPath, text + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static JsonArray Array(IEnumerable<(string Path, string Sha256)> entries)
    {
        var array = new JsonArray();
        foreach (var (path, hash) in entries.OrderBy(static entry => entry.Path, PathComparer))
        {
            array.Add(new JsonObject
            {
                ["path"] = path,
                ["sha256"] = hash,
            });
        }

        return array;
    }
}