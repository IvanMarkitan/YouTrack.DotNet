using Microsoft.CodeAnalysis;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// One source the generator adds, as the hint it is filed under and the exact text. Both are
/// strings, so two runs that answer the same sources compare equal and the compiler can reuse them.
/// </summary>
/// <param name="HintName">The hint Roslyn files the source under, with '/' for a folder.</param>
/// <param name="Text">The file's CRLF text, without a byte-order mark.</param>
internal sealed record ApiSource(string HintName, string Text);

/// <summary>
/// One lint finding as the build reports it: the rule's diagnostic id, its severity, its text and
/// the document it was read from. Every part is a value, so an unchanged rebuild reuses the item.
/// </summary>
/// <param name="Id">The diagnostic id the rule's case gives it, such as <c>OPENAPIVersionMissing</c>.</param>
/// <param name="Severity">The severity the finding's lint severity maps to.</param>
/// <param name="Message">The text the CLI prints and the build reports.</param>
/// <param name="Path">The document the finding was read from.</param>
internal sealed record ApiDiagnostic(string Id, DiagnosticSeverity Severity, string Message, string Path);

/// <summary>
/// One item a document generated: a single file to add, one lint finding to report, or the one
/// sentence saying the document generated nothing. The pipeline flattens a document's answer into
/// these, so each file is its own step and two runs that answer the same item compare equal.
/// </summary>
internal abstract record GenerationEntry
{
    private GenerationEntry() { }

    /// <summary>One file the document generated.</summary>
    public sealed record Source(ApiSource File) : GenerationEntry;

    /// <summary>One lint finding the build reports.</summary>
    public sealed record Note(ApiDiagnostic Finding) : GenerationEntry;

    /// <summary>The one item of a document that generated nothing.</summary>
    public sealed record Refused(string Failure) : GenerationEntry;
}

/// <summary>
/// What one document generated: its sources in ordinal hint order, the findings it reported, or the
/// sentence naming why it generated nothing. The record compares both lists by value — a record's own
/// equality would hold each one by reference — because this value is what Roslyn caches between
/// builds.
/// </summary>
/// <param name="Sources">Every file the document generated, sorted by hint name.</param>
/// <param name="Diagnostics">Every lint finding the document reported, in the order lint read them.</param>
/// <param name="Failure">Why the document generated nothing, or null when it generated.</param>
internal sealed record GenerationOutput(
    IReadOnlyList<ApiSource> Sources,
    IReadOnlyList<ApiDiagnostic> Diagnostics,
    string? Failure)
{
    /// <summary>A generated document with no findings.</summary>
    public static GenerationOutput Of(IReadOnlyList<ApiSource> sources, IReadOnlyList<ApiDiagnostic> diagnostics) =>
        new(sources, diagnostics, null);

    /// <summary>An answer that generated nothing and says why.</summary>
    public static GenerationOutput Failed(string failure) => new([], [], failure);

    /// <summary>The answer as one item per file and per finding, or the single item of a refusal.</summary>
    public IEnumerable<GenerationEntry> Entries()
    {
        if (Failure is { } failure)
        {
            yield return new GenerationEntry.Refused(failure);
            yield break;
        }

        foreach (var source in Sources)
        {
            yield return new GenerationEntry.Source(source);
        }

        foreach (var diagnostic in Diagnostics)
        {
            yield return new GenerationEntry.Note(diagnostic);
        }
    }

    public bool Equals(GenerationOutput? other) =>
        other is not null &&
        Failure == other.Failure &&
        Same(Sources, other.Sources) &&
        Same(Diagnostics, other.Diagnostics);

    public override int GetHashCode()
    {
        var hash = Failure is null ? 17 : Failure.GetHashCode();
        foreach (var source in Sources)
        {
            hash = unchecked((hash * 31) + source.GetHashCode());
        }

        foreach (var diagnostic in Diagnostics)
        {
            hash = unchecked((hash * 31) + diagnostic.GetHashCode());
        }

        return hash;
    }

    private static bool Same<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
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
            if (!EqualityComparer<T>.Default.Equals(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }
}