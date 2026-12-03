namespace OpenApiDotNetCodeGen;

public enum RefreshStatus
{
    Succeeded,
    Problems,
    Rejected,
    Failed,
}

/// <summary>
/// The step a failed refresh stopped at, so a caller need not read the message to tell a dropped
/// connection from a defect in the generator itself.
/// </summary>
public enum RefreshFailure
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
    /// The step that threw when <see cref="Status"/> is <see cref="RefreshStatus.Failed"/>; the message
    /// names the file a write could not replace but not the stage it came from.
    /// </summary>
    public RefreshFailure Failure { get; init; }

    /// <summary>A transport or write failure, already phrased for the <c>error:</c> line.</summary>
    public string? Error { get; init; }

    /// <summary>The file that was written; set on a failure only when the write itself completed.</summary>
    public string? Destination { get; init; }

    public string? Description { get; init; }

    public PatchSummary Patch { get; init; } = new(0, 0, 0, 0);

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<string> Problems { get; init; } = [];

    public IReadOnlyList<LintFinding> LintFindings { get; init; } = [];
}