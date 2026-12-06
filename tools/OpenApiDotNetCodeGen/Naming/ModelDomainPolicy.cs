using System.Text.Json.Nodes;

namespace OpenApiDotNetCodeGen;

/// <summary>
/// Chooses the folder a model is written to. Two policies need no knowledge of a product — every
/// model in one folder, or the leading word of the type name, which is the default and skips a
/// leading version word the way a path does — and a JSON rule list, named directly or found beside
/// the document, describes a product's own grouping without any of it living in the generator.
/// </summary>
internal sealed class ModelDomainPolicy
{
    /// <summary>Every model goes to the fallback folder.</summary>
    public const string Flat = "flat";

    /// <summary>The leading word of the type name becomes the folder, the default.</summary>
    public const string Prefix = "prefix";

    /// <summary>The rule file beside the document, named after its platform.</summary>
    public const string Beside = "beside";

    private readonly IReadOnlyList<Rule> _rules;
    private readonly bool _flat;

    private ModelDomainPolicy(bool flat, IReadOnlyList<Rule> rules, string fallback, string? filePath)
    {
        _flat = flat;
        _rules = rules;
        Fallback = fallback;
        FilePath = filePath;
    }

    /// <summary>The folder a name no rule matches is written to.</summary>
    public string Fallback { get; }

    /// <summary>The rule file that was read, or null for <c>prefix</c> and <c>flat</c>.</summary>
    public string? FilePath { get; }

    /// <summary>How many rules were read; zero for <c>prefix</c>, <c>flat</c> and an empty list.</summary>
    public int RuleCount => _rules.Count;

    /// <summary>True when every model goes to <see cref="Fallback"/>.</summary>
    public bool IsFlat => _flat;

    /// <summary>
    /// Reads one of the four policy words, or the rule file <paramref name="specPath"/> pairs with
    /// when the word is <c>beside</c>. A rule file that cannot be used is a failure rather than an
    /// exception, so the run reports it as one.
    /// </summary>
    public static Result<ModelDomainPolicy, ModelDomainFailure> For(
        string? value,
        string fallback,
        string specPath)
    {
        if (string.IsNullOrWhiteSpace(value) || string.Equals(value, Prefix, StringComparison.Ordinal))
        {
            return Result<ModelDomainPolicy, ModelDomainFailure>.Ok(
                new ModelDomainPolicy(flat: false, rules: [], fallback, filePath: null));
        }

        if (string.Equals(value, Flat, StringComparison.Ordinal))
        {
            return Result<ModelDomainPolicy, ModelDomainFailure>.Ok(
                new ModelDomainPolicy(flat: true, rules: [], fallback, filePath: null));
        }

        if (string.Equals(value, Beside, StringComparison.Ordinal))
        {
            var beside = SpecCompanionFile.ModelDomains(specPath);
            if (!File.Exists(beside))
            {
                return Result<ModelDomainPolicy, ModelDomainFailure>.Fail(
                    new ModelDomainFailure.MissingRuleFile(beside));
            }

            return Load(beside, fallback);
        }

        return Load(value, fallback);
    }

    /// <summary>Reads an ordered rule list; the first matching rule names the folder.</summary>
    public static Result<ModelDomainPolicy, ModelDomainFailure> Load(string path, string fallback)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception exception)
        {
            return Result<ModelDomainPolicy, ModelDomainFailure>.Fail(
                new ModelDomainFailure.UnreadableFile(path, exception.Message));
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text);
        }
        catch (Exception exception)
        {
            return Result<ModelDomainPolicy, ModelDomainFailure>.Fail(
                new ModelDomainFailure.NotJson(path, exception.Message));
        }

        if (root is not JsonObject document || document["rules"] is not JsonArray entries)
        {
            return Result<ModelDomainPolicy, ModelDomainFailure>.Fail(
                new ModelDomainFailure.NoRules(path));
        }

        var rules = new List<Rule>(entries.Count);
        for (var index = 0; index < entries.Count; index++)
        {
            var rule = Rule.Parse(entries[index], path, index + 1);
            if (rule.Failed)
            {
                return Result<ModelDomainPolicy, ModelDomainFailure>.Fail(rule.Failure!);
            }

            rules.Add(rule.Value);
        }

        return Result<ModelDomainPolicy, ModelDomainFailure>.Ok(
            new ModelDomainPolicy(
                flat: false,
                rules,
                fallback,
                filePath: Path.GetFullPath(path)));
    }

    /// <summary>The folder for one C# type name.</summary>
    public string Resolve(string typeName)
    {
        if (_flat)
        {
            return Fallback;
        }

        if (_rules.Count == 0)
        {
            return LeadingWord(typeName);
        }

        foreach (var rule in _rules)
        {
            if (rule.Matches(typeName))
            {
                return rule.Folder;
            }
        }

        return Fallback;
    }

    /// <summary>True only when no rule matched, so the run can say the folder is the fallback.</summary>
    public bool FallsBack(string typeName) =>
        !_flat && _rules.Count > 0 && !_rules.Any(rule => rule.Matches(typeName));

    /// <summary>
    /// <c>TaxProductOptions</c> becomes <c>Tax</c> and <c>V2BillingMeterEvent</c> becomes
    /// <c>Billing</c>; a single word is its own folder, and a name that is only a version word keeps
    /// its own name.
    /// </summary>
    internal static string LeadingWord(string name)
    {
        var start = 0;
        while (start < name.Length)
        {
            var end = WordEnd(name, start);
            if (!EndpointNaming.IsVersionSegment(name[start..end]))
            {
                return name[start..end];
            }

            start = end;
        }

        return name;
    }

    /// <summary>The index one past the word that begins at <paramref name="start"/>.</summary>
    private static int WordEnd(string name, int start)
    {
        for (var index = start + 1; index < name.Length; index++)
        {
            if (char.IsUpper(name[index]) && !char.IsUpper(name[index - 1]))
            {
                return index;
            }
        }

        return name.Length;
    }

    /// <summary>
    /// The text the leading word is cut from: a leading version run plus the first word after it, so
    /// <c>V2BillingMeterEvent</c> gives <c>V2Billing</c> and a rule can prefix the whole run back to
    /// the folder <see cref="LeadingWord"/> names. A name that is only a version word is itself.
    /// </summary>
    internal static string DomainKey(string name)
    {
        var start = 0;
        while (start < name.Length)
        {
            var end = WordEnd(name, start);
            if (!EndpointNaming.IsVersionSegment(name[start..end]))
            {
                return name[..end];
            }

            start = end;
        }

        return name;
    }

    private sealed record Rule(string Kind, string Value, string Folder)
    {
        public static Result<Rule, ModelDomainFailure> Parse(JsonNode? node, string path, int position)
        {
            if (node is not JsonObject entry)
            {
                return Result<Rule, ModelDomainFailure>.Fail(
                    new ModelDomainFailure.RuleNotObject(path, position));
            }

            var kinds = new (string Kind, string? Value)[]
            {
                ("exact", Text(entry["exact"])),
                ("prefix", Text(entry["prefix"])),
                ("suffix", Text(entry["suffix"])),
                ("contains", Text(entry["contains"])),
            };
            var given = kinds.Where(static kind => kind.Value is not null).ToList();
            if (given.Count != 1 || given[0].Value is not { Length: > 0 } value)
            {
                return Result<Rule, ModelDomainFailure>.Fail(
                    new ModelDomainFailure.NoMatcher(path, position));
            }

            if (Text(entry["folder"]) is not { Length: > 0 } folder ||
                FileNameRules.ContainsReserved(folder))
            {
                return Result<Rule, ModelDomainFailure>.Fail(
                    new ModelDomainFailure.NoFolder(path, position));
            }

            return Result<Rule, ModelDomainFailure>.Ok(new Rule(given[0].Kind, value, folder));
        }

        public bool Matches(string name) => Kind switch
        {
            "exact" => string.Equals(name, Value, StringComparison.Ordinal),
            "prefix" => name.StartsWith(Value, StringComparison.Ordinal),
            "suffix" => name.EndsWith(Value, StringComparison.Ordinal),
            _ => name.Contains(Value, StringComparison.Ordinal),
        };

        private static string? Text(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }
}
