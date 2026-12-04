using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// The on-disk form of a model-domain rule list: the <c>exact</c> rules that reproduce one emitted
/// layout, in a file <see cref="ModelDomainPolicy"/> reads back.
/// </summary>
internal static class ModelDomainFile
{
    /// <summary>The emitted models under a tree as (type, folder) pairs, ordered by type name.</summary>
    public static IReadOnlyList<(string Type, string Folder)> Read(string modelsDirectory, string fileSuffix)
    {
        var rules = new List<(string Type, string Folder)>();
        if (!Directory.Exists(modelsDirectory))
        {
            return rules;
        }

        var tail = fileSuffix.Length == 0 ? ".cs" : fileSuffix;
        foreach (var file in Directory.EnumerateFiles(modelsDirectory, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            if (!name.EndsWith(tail, StringComparison.Ordinal) || name.Length == tail.Length)
            {
                continue;
            }

            var folder = Path.GetFileName(Path.GetDirectoryName(file)!);
            rules.Add((name[..^tail.Length], folder));
        }

        rules.Sort(static (left, right) => string.CompareOrdinal(left.Type, right.Type));
        return rules;
    }

    /// <summary>Writes one exact rule per pair; every rule is exact, so the order is only cosmetic.</summary>
    public static void Write(string path, IReadOnlyList<(string Type, string Folder)> rules)
    {
        var entries = new JsonArray();
        foreach (var (type, folder) in rules)
        {
            entries.Add(new JsonObject { ["exact"] = type, ["folder"] = folder });
        }

        var text = new JsonObject { ["rules"] = entries }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true });

        // The repository keeps every text file with CRLF line endings.
        File.WriteAllText(
            path,
            text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal) +
            "\r\n");
    }
}