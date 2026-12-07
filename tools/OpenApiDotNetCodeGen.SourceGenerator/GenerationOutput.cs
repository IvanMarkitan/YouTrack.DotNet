namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// One source the generator adds, as the hint it is filed under and the exact text. Both are
/// strings, so two runs that answer the same sources compare equal and the compiler can reuse them.
/// </summary>
/// <param name="HintName">The hint Roslyn files the source under, with '/' for a folder.</param>
/// <param name="Text">The file's CRLF text, without a byte-order mark.</param>
internal sealed record ApiSource(string HintName, string Text);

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