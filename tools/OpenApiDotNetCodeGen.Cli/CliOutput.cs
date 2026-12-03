namespace OpenApiDotNetCodeGen.Cli;

/// <summary>Prints the engine's findings the way the generator always has; the library itself prints nothing.</summary>
internal static class CliOutput
{
    public static void WriteLint(IReadOnlyList<LintFinding> findings, TextWriter output)
    {
        if (findings.Count == 0)
        {
            return;
        }

        var errors = findings.Count(finding => finding.Severity == LintSeverity.Error);
        var warnings = findings.Count(finding => finding.Severity == LintSeverity.Warning);
        var fixedCount = findings.Count(finding => finding.Severity == LintSeverity.Fixed);

        output.WriteLine($"lint:       {errors} error(s), {warnings} warning(s), {fixedCount} fixed");
        foreach (var finding in findings)
        {
            output.WriteLine($"{Label(finding.Severity)} {finding.Message}");
        }
    }

    public static void WriteSchemaInvalid(
        string path,
        string? version,
        IReadOnlyList<SchemaFinding> findings,
        TextWriter error)
    {
        error.WriteLine(
            $"invalid:    {path}: {findings.Count} finding(s) against the official " +
            $"OpenAPI {version ?? "unknown"} schema");
        foreach (var finding in findings.Take(100))
        {
            error.WriteLine($"  {finding.Location}: {finding.Message}");
        }

        if (findings.Count > 100)
        {
            error.WriteLine($"  ... {findings.Count - 100} more");
        }
    }

    public static void WritePatch(PatchSummary patch, IReadOnlyList<string> warnings, TextWriter output)
    {
        if (patch.HasChanges)
        {
            output.WriteLine(
                $"fixed:      patched in memory (security {patch.SecurityFixed}, " +
                $"credentials {patch.CredentialsRemoved}, discriminators {patch.DiscriminatorsFixed}, " +
                $"$ref siblings {patch.RefSiblingsWrapped})");
        }

        foreach (var warning in warnings)
        {
            output.WriteLine($"warning:    {warning}");
        }
    }

    /// <summary>Names the step a failed refresh stopped at, as the stable word a script can read.</summary>
    public static string FailureWord(RefreshFailure failure) => failure switch
    {
        RefreshFailure.Download => "download",
        RefreshFailure.Read => "read",
        RefreshFailure.Patch => "patch",
        RefreshFailure.Name => "name",
        RefreshFailure.Write => "write",
        RefreshFailure.Scan => "scan",
        _ => "unknown",
    };

    private static string Label(LintSeverity severity) => severity switch
    {
        LintSeverity.Error => "error:     ",
        LintSeverity.Warning => "warning:   ",
        _ => "fixed:     ",
    };
}