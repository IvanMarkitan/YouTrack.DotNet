namespace OpenApiDotNetCodeGen;

/// <summary>
/// The lists one scaffold pass answers through: the files it wrote, the ones a tree already held,
/// every path it targeted with the hash of what it wrote or found, and the warnings a kept file
/// raised. They are the caller's lists rather than the pass's, so a run reads what the pass did
/// without the pass knowing what a run wants.
/// </summary>
internal sealed record ScaffoldJournal(
    List<GeneratedSource> Outgoing,
    List<string> Kept,
    List<string> Produced,
    List<(string Path, string Sha256)> Owned,
    List<string> Warnings);