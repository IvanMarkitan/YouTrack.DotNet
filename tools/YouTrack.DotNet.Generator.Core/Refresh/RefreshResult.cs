namespace YouTrack.DotNet.Generator;

public enum RefreshStatus
{
    Succeeded,
    Problems,
    Rejected,
    Failed,
}

/// <summary>What one refresh run fetched, patched and wrote; the CLI prints it and picks the exit code.</summary>
public sealed record RefreshResult
{
    public required RefreshStatus Status { get; init; }

    /// <summary>A transport or write failure, already phrased for the <c>error:</c> line.</summary>
    public string? Error { get; init; }

    public string? Destination { get; init; }

    public string? Description { get; init; }

    public PatchSummary Patch { get; init; } = new(0, 0, 0, 0);

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<string> Problems { get; init; } = [];

    public IReadOnlyList<LintFinding> LintFindings { get; init; } = [];
}