namespace OpenApiDotNetCodeGen;

public enum LintSeverity
{
    Error,
    Warning,
    Fixed,
}

public sealed record LintFinding(LintSeverity Severity, string Message);

/// <summary>What one lint run found, and what it repaired when fixes were allowed.</summary>
internal sealed record LintReport(IReadOnlyList<LintFinding> Findings)
{
    public int ErrorCount => Findings.Count(static finding => finding.Severity == LintSeverity.Error);

    public int FixedCount => Findings.Count(static finding => finding.Severity == LintSeverity.Fixed);
}

/// <summary>
/// The one list a lint run fills while it checks. It is created and consumed inside
/// <see cref="SpecLint.Analyze"/> and never outlives the run; the report is the value it becomes.
/// </summary>
internal static class FindingList
{
    public static void Error(this List<LintFinding> findings, string message) =>
        findings.Add(new LintFinding(LintSeverity.Error, message));

    public static void Warning(this List<LintFinding> findings, string message) =>
        findings.Add(new LintFinding(LintSeverity.Warning, message));

    public static void Fixed(this List<LintFinding> findings, string message) =>
        findings.Add(new LintFinding(LintSeverity.Fixed, message));
}