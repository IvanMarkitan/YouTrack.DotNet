using Microsoft.CodeAnalysis;

namespace OpenApiDotNetCodeGen.SourceGenerator;

/// <summary>
/// Reads a lint finding as a compiler diagnostic. The case is the rule's identity, so its name is
/// the diagnostic id — <c>OPENAPIVersionMissing</c> — and <see cref="LintFinding.Match"/> decides the
/// severity and the text, so nothing is parsed back out of the printed sentence. The CLI keeps
/// printing the same findings and its own exit codes; a build sees them as diagnostics instead.
/// </summary>
internal static class LintDiagnostics
{
    /// <summary>The category every lint diagnostic belongs to, the analyzer's own.</summary>
    public const string Category = "OpenApiDotNetCodeGen";

    /// <summary>The id one finding is reported under: its case's name after <c>OPENAPI</c>.</summary>
    public static string Id(LintFinding finding) => "OPENAPI" + finding.GetType().Name;

    /// <summary>One finding as the diagnostic a build reports, placed at the document it was read from.</summary>
    public static ApiDiagnostic At(string path, LintFinding finding) =>
        new(Id(finding), Severity(finding.Severity), finding.Message, path);

    /// <summary>The descriptor a reported diagnostic was built from, named after the rule it found.</summary>
    public static DiagnosticDescriptor Descriptor(ApiDiagnostic diagnostic) =>
        new(
            diagnostic.Id,
            title: diagnostic.Message,
            messageFormat: "{0}",
            category: Category,
            defaultSeverity: diagnostic.Severity,
            isEnabledByDefault: true,
            description: "A lint finding in the OpenAPI document the generator read.");

    private static DiagnosticSeverity Severity(LintSeverity severity) =>
        severity switch
        {
            LintSeverity.Error => DiagnosticSeverity.Error,
            LintSeverity.Warning => DiagnosticSeverity.Warning,
            _ => DiagnosticSeverity.Info,
        };
}