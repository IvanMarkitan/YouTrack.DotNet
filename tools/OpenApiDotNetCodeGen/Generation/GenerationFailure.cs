namespace OpenApiDotNetCodeGen;

/// <summary>
/// Why a run stopped before it wrote a tree, as data rather than as a sentence: each case carries the
/// paths, counts and names it needs and spells the detail the run reports.
/// </summary>
public abstract record GenerationFailure : CodeGenFailure
{
    /// <summary>The run named no document: neither a path nor text the caller already held.</summary>
    public sealed record NoDocument : GenerationFailure
    {
        public override string Message =>
            "no document was named: pass a spec path, or the text of one the caller already holds.";
    }
    /// <summary>The json-schema folder the run was given cannot be turned into a path.</summary>
    public sealed record UnusablePath(string Path, string Reason) : GenerationFailure
    {
        public override string Message => $"json schema: '{Path}' is not a usable path: {Reason}";
    }

    /// <summary>The json-schema folder is, or sits inside, a tree the swap would delete.</summary>
    public sealed record OverlappingFolder(string Path, string Tree) : GenerationFailure
    {
        public override string Message =>
            $"json schema: '{Path}' overlaps the generated tree '{Tree}'; choose another folder.";
    }

    /// <summary>
    /// A strict run found models no rule claims. <paramref name="Names"/> is the whole list; the
    /// message reads the first ten so one wide folder cannot fill the report.
    /// </summary>
    public sealed record UnmatchedDomains(int Count, string Fallback, IReadOnlyList<string> Names)
        : GenerationFailure
    {
        public override string Message =>
            $"strict model domains: {Count} model(s) match no rule and would be written to " +
            $"'{Fallback}': {string.Join(", ", Names.Take(10))}" +
            (Names.Count > 10 ? $" and {Names.Count - 10} more" : string.Empty) +
            ". Add a rule or drop --strict-model-domains.";
    }

    /// <summary>A scaffolded client needs a real base URL, and the document offers none.</summary>
    public sealed record NoBaseUrlForScaffold : GenerationFailure
    {
        public override string Message =>
            "the document has no absolute servers[0].url and no base URL was given; " +
            "a scaffolded client needs a real one.";
    }

    /// <summary>The staged trees could not be swapped in, so the previous tree stays as it was.</summary>
    public sealed record SwapFailed(string Reason) : GenerationFailure
    {
        public override string Message => $"could not be generated: {Reason}";
    }
}