namespace OpenApiDotNetCodeGen;

/// <summary>What one lint run found, and what it repaired when fixes were allowed.</summary>
internal sealed record LintReport(IReadOnlyList<LintFinding> Findings)
{
    public int ErrorCount => Findings.Count(static finding => finding.Severity == LintSeverity.Error);

    public int FixedCount => Findings.Count(static finding => finding.Severity == LintSeverity.Fixed);
}