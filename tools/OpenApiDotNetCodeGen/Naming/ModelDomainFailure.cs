namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why a model-domain rule file could not be read or written, as data rather than as a sentence: each
/// case carries the file, the rule position and whatever else it needs, and spells the message the run
/// reports.
/// </summary>
public abstract record ModelDomainFailure : CodeGenFailure
{
    /// <summary>What a rule file may hold, spelled after the file's name when it holds something else.</summary>
    internal const string Usage =
        "needs 'flat', 'prefix', 'beside', or a JSON file holding a \"rules\" array of " +
        "{ \"prefix|suffix|contains|exact\": \"name\", \"folder\": \"folder\" } entries.";

    /// <summary>The line the run prints for this failure.</summary>
    public abstract override string Message { get; }

    /// <summary><c>beside</c> was asked for, and no rule file sits next to the document.</summary>
    public sealed record MissingRuleFile(string Beside) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: no rule file beside the document; expected '{Beside}'.";
    }

    /// <summary>The path exists as text but the file behind it cannot be read.</summary>
    public sealed record UnreadableFile(string Path, string Reason) : ModelDomainFailure
    {
        public override string Message => $"model domains: '{Path}' cannot be read: {Reason}";
    }

    /// <summary>The file was read, but its text is not JSON.</summary>
    public sealed record NotJson(string Path, string Reason) : ModelDomainFailure
    {
        public override string Message => $"model domains: '{Path}' is not JSON: {Reason}";
    }

    /// <summary>The file is JSON, but not an object holding a <c>rules</c> array.</summary>
    public sealed record NoRules(string Path) : ModelDomainFailure
    {
        public override string Message => $"model domains: '{Path}' {Usage}";
    }

    /// <summary>A member of <c>rules</c> is not an object, so it names no matcher and no folder.</summary>
    public sealed record RuleNotObject(string Path, int Position) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: '{Path}' rule {Position} is not an object; {Usage}";
    }

    /// <summary>A rule names no matcher, or more than one, so it cannot decide anything.</summary>
    public sealed record NoMatcher(string Path, int Position) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: '{Path}' rule {Position} needs exactly one of " +
            $"'exact', 'prefix', 'suffix' or 'contains'. {Usage}";
    }

    /// <summary>A rule names no folder, or one a file name cannot hold.</summary>
    public sealed record NoFolder(string Path, int Position) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: '{Path}' rule {Position} needs a 'folder' with no path characters.";
    }

    /// <summary>The rule file the run was asked to write names a path the file system refuses.</summary>
    public sealed record UnusableOutput(string Path, string Reason) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: '{Path}' is not a usable path: {Reason}";
    }

    /// <summary>The rule file the run was asked to write is a directory.</summary>
    public sealed record OutputIsDirectory(string Path) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: '{Path}' is a directory; name the file to write.";
    }

    /// <summary>The rule file the run was asked to write is the document the run reads.</summary>
    public sealed record OutputIsDocument(string Path) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: '{Path}' is the document this run reads; name another file to write.";
    }

    /// <summary>The rule file the run was asked to write is the rule file the run reads.</summary>
    public sealed record OutputIsRuleFile(string Path) : ModelDomainFailure
    {
        public override string Message =>
            $"model domains: '{Path}' is the rule file this run reads; name another file to write.";
    }
}