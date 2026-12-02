namespace YouTrack.DotNet.Generator;

public enum LintSeverity
{
    Error,
    Warning,
    Fixed,
}

public sealed record LintFinding(LintSeverity Severity, string Message);

/// <summary>What one lint run found, and what it repaired when fixes were allowed.</summary>
internal sealed class LintReport
{
    public List<LintFinding> Findings { get; } = [];

    public int ErrorCount => Findings.Count(static finding => finding.Severity == LintSeverity.Error);

    public int FixedCount => Findings.Count(static finding => finding.Severity == LintSeverity.Fixed);

    public void Error(string message) => Findings.Add(new LintFinding(LintSeverity.Error, message));

    public void Warning(string message) => Findings.Add(new LintFinding(LintSeverity.Warning, message));

    public void Fixed(string message) => Findings.Add(new LintFinding(LintSeverity.Fixed, message));
}