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

    /// <summary>
    /// Writes one exact rule per pair and answers how many rules it wrote; every rule is exact, so
    /// the order is only cosmetic.
    /// </summary>
    public static int Write(string path, IReadOnlyList<(string Type, string Folder)> models) =>
        WriteRules(path, models.Select(static model => ("exact", model.Type, model.Folder)).ToList());

    /// <summary>
    /// Writes the layout as one <c>prefix</c> rule per leading name run a folder holds — the version
    /// run plus the word after it, so <c>V2BillingMeterEvent</c> and <c>BillingAlert</c> both reach
    /// <c>Billing</c> — with an <c>exact</c> rule for any model a prefix would take from its folder.
    /// A leading-word layout therefore costs a few lines per folder instead of one per model, and
    /// the rules still reproduce the layout: exact rules come first and prefix rules run longest
    /// first, so a shorter run cannot capture a longer one's types.
    /// </summary>
    public static int WriteCompact(string path, IReadOnlyList<(string Type, string Folder)> models) =>
        WriteRules(path, Compact(models));

    /// <summary>The ordered rules <see cref="WriteCompact"/> writes for one emitted layout.</summary>
    internal static IReadOnlyList<(string Kind, string Value, string Folder)> Compact(
        IReadOnlyList<(string Type, string Folder)> models)
    {
        var exact = new List<(string Type, string Folder)>();
        var prefixes = models
            .GroupBy(static model => model.Folder)
            .SelectMany(group => group
                .Select(model => ModelDomainPolicy.DomainKey(model.Type))
                .Distinct(StringComparer.Ordinal)
                .Select(key => (Word: key, Folder: group.Key)))
            .ToList();

        prefixes.Sort(static (left, right) =>
        {
            var length = right.Word.Length.CompareTo(left.Word.Length);
            return length != 0 ? length : string.CompareOrdinal(left.Word, right.Word);
        });

        // A shared run — two folders holding an Invoice, or a type named exactly like another
        // folder's run — could take a model from its folder; the exact rule that precedes every
        // prefix rule keeps that model where it is.
        foreach (var model in models)
        {
            if (Resolve(model.Type, exact, prefixes) != model.Folder)
            {
                exact.Add(model);
            }
        }

        exact.Sort(static (left, right) => string.CompareOrdinal(left.Type, right.Type));
        var rules = new List<(string Kind, string Value, string Folder)>(exact.Count + prefixes.Count);
        rules.AddRange(exact.Select(static model => ("exact", model.Type, model.Folder)));
        rules.AddRange(prefixes.Select(static prefix => ("prefix", prefix.Word, prefix.Folder)));
        return rules;
    }

    private static string? Resolve(
        string type,
        IReadOnlyList<(string Type, string Folder)> exact,
        IReadOnlyList<(string Word, string Folder)> prefixes)
    {
        foreach (var (name, folder) in exact)
        {
            if (string.Equals(name, type, StringComparison.Ordinal))
            {
                return folder;
            }
        }

        foreach (var (word, folder) in prefixes)
        {
            if (type.StartsWith(word, StringComparison.Ordinal))
            {
                return folder;
            }
        }

        return null;
    }

    private static int WriteRules(string path, IReadOnlyList<(string Kind, string Value, string Folder)> rules)
    {
        var entries = new JsonArray();
        foreach (var (kind, value, folder) in rules)
        {
            entries.Add(new JsonObject { [kind] = value, ["folder"] = folder });
        }

        var text = new JsonObject { ["rules"] = entries }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true });

        // The repository keeps every text file with CRLF line endings.
        GeneratedFileWriter.Text(
            path,
            text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal) +
            "\r\n");
        return rules.Count;
    }
}