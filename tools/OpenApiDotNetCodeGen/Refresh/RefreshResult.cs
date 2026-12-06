namespace OpenApiDotNetCodeGen;

public enum RefreshStatus
{
    Succeeded,
    Problems,
    Rejected,
    Failed,
}

/// <summary>
/// The step a refresh stopped at, so a caller need not read the failure to tell a dropped connection
/// from a defect in the generator itself.
/// </summary>
public enum RefreshStage
{
    None,
    Download,
    Read,
    Patch,
    Name,
    Write,
    Scan,
}

/// <summary>What one refresh run fetched, patched and wrote; the CLI prints it and picks the exit code.</summary>
public sealed record RefreshResult
{
    public required RefreshStatus Status { get; init; }

    /// <summary>
    /// The step the run had reached when <see cref="Status"/> became <see cref="RefreshStatus.Failed"/>.
    /// </summary>
    public RefreshStage Stage { get; init; }

    /// <summary>
    /// The failure that stopped the run, or null when nothing did; a download, a write or a document
    /// the run could not name or read, and the CLI spells the <c>error:</c> line from it.
    /// </summary>
    public CodeGenFailure? Failure { get; init; }

    /// <summary>The file that was written; set on a failure only when the write itself completed.</summary>
    public string? Destination { get; init; }

    public string? Description { get; init; }

    public PatchSummary Patch { get; init; } = new(0, 0, 0, 0);

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<string> Problems { get; init; } = [];

    public IReadOnlyList<LintFinding> LintFindings { get; init; } = [];
}