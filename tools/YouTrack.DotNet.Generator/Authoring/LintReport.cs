namespace YouTrack.DotNet.Generator;

internal enum LintSeverity
{
    Error,
    Warning,
    Fixed,
}

internal sealed record LintFinding(LintSeverity Severity, string Message);

/// <summary>What one lint run found, and what it repaired when fixes were allowed.</summary>
internal sealed class LintReport
{
    public List<LintFinding> Findings { get; } = [];

    public int ErrorCount => Findings.Count(static finding => finding.Severity == LintSeverity.Error);

    public int WarningCount => Findings.Count(static finding => finding.Severity == LintSeverity.Warning);

    public int FixedCount => Findings.Count(static finding => finding.Severity == LintSeverity.Fixed);

    public void Error(string message) => Findings.Add(new LintFinding(LintSeverity.Error, message));

    public void Warning(string message) => Findings.Add(new LintFinding(LintSeverity.Warning, message));

    public void Fixed(string message) => Findings.Add(new LintFinding(LintSeverity.Fixed, message));

    /// <summary>Prints nothing for a clean document, so the usual run stays quiet.</summary>
    public void Write(TextWriter output)
    {
        if (Findings.Count == 0)
        {
            return;
        }

        output.WriteLine($"lint:       {ErrorCount} error(s), {WarningCount} warning(s), {FixedCount} fixed");
        foreach (var finding in Findings)
        {
            output.WriteLine($"{Label(finding.Severity)} {finding.Message}");
        }
    }

    private static string Label(LintSeverity severity) => severity switch
    {
        LintSeverity.Error => "error:     ",
        LintSeverity.Warning => "warning:   ",
        _ => "fixed:     ",
    };
}