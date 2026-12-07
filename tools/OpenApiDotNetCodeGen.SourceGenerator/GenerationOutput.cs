namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// One source the generator adds, as the hint it is filed under and the exact text. Both are
/// strings, so two runs that answer the same sources compare equal and the compiler can reuse them.
/// </summary>
/// <param name="HintName">The hint Roslyn files the source under, with '/' for a folder.</param>
/// <param name="Text">The file's CRLF text, without a byte-order mark.</param>
internal sealed record ApiSource(string HintName, string Text);

/// <summary>
/// One item a document generated: a single file to add, or the one sentence saying the document
/// generated none. The pipeline flattens a document's answer into these, so each file is its own
/// step and two runs that answer the same file compare equal.
/// </summary>
/// <param name="Source">The file to add, or null when the document failed.</param>
/// <param name="Failure">Why the document generated nothing, or null when it generated.</param>
internal sealed record GenerationEntry(ApiSource? Source, string? Failure)
{
    /// <summary>One file the document generated.</summary>
    public static GenerationEntry Of(ApiSource source) => new(source, null);

    /// <summary>The one item of a document that generated nothing.</summary>
    public static GenerationEntry Refused(string failure) => new(null, failure);
}

/// <summary>
/// What one document generated: its sources in ordinal hint order, or the sentence naming why it
/// generated none. The record compares its sources by value — a record's own equality would hold the
/// list by reference — because this value is what Roslyn caches between builds.
/// </summary>
/// <param name="Sources">Every file the document generated, sorted by hint name.</param>
/// <param name="Failure">Why the document generated nothing, or null when it generated.</param>
internal sealed record GenerationOutput(IReadOnlyList<ApiSource> Sources, string? Failure)
{
    /// <summary>An answer that generated nothing and says why.</summary>
    public static GenerationOutput Failed(string failure) => new([], failure);

    /// <summary>The answer as one item per file, or the single item of a refusal.</summary>
    public IEnumerable<GenerationEntry> Entries()
    {
        if (Failure is { } failure)
        {
            yield return GenerationEntry.Refused(failure);
            yield break;
        }

        foreach (var source in Sources)
        {
            yield return GenerationEntry.Of(source);
        }
    }

    public bool Equals(GenerationOutput? other) =>
        other is not null && Failure == other.Failure && SameSources(Sources, other.Sources);

    public override int GetHashCode()
    {
        var hash = Failure is null ? 17 : Failure.GetHashCode();
        foreach (var source in Sources)
        {
            hash = unchecked((hash * 31) + source.GetHashCode());
        }

        return hash;
    }

    private static bool SameSources(IReadOnlyList<ApiSource> left, IReadOnlyList<ApiSource> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index] != right[index])
            {
                return false;
            }
        }

        return true;
    }
}