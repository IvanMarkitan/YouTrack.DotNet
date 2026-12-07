using Microsoft.CodeAnalysis;
using OpenApiDotNetCodeGen.SourceGenerator;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Pins the bridge from a lint finding to a compiler diagnostic: every rule reports under its own
/// id, named after the case that found it, and the lint severity decides the diagnostic severity.
/// </summary>
public sealed class LintDiagnosticsTests
{
    [Fact]
    public void Diagnostic_EveryRuleReportsUnderItsOwnId()
    {
        var ids = Cases().Select(LintDiagnostics.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(108, ids.Count);
        Assert.All(ids, static id => Assert.Matches("^OPENAPI[A-Za-z0-9]+$", id));
        Assert.All(
            Cases(),
            finding => Assert.Equal(
                "OPENAPI" + finding.GetType().Name,
                LintDiagnostics.Id(finding)));
    }

    [Fact]
    public void Diagnostic_TheLintSeverityDecidesTheDiagnosticSeverity()
    {
        var pairs = Cases()
            .Select(finding => (finding.Severity, Diagnostic: LintDiagnostics.At("pets.openapi.json", finding)))
            .ToList();

        Assert.All(
            pairs,
            pair => Assert.Equal(
                pair.Severity switch
                {
                    LintSeverity.Error => DiagnosticSeverity.Error,
                    LintSeverity.Warning => DiagnosticSeverity.Warning,
                    _ => DiagnosticSeverity.Info,
                },
                pair.Diagnostic.Severity));
        Assert.All(pairs, static pair => Assert.Equal("pets.openapi.json", pair.Diagnostic.Path));
        Assert.Equal(
            "missing 'openapi' version; expected OpenAPI 3.0.x, 3.1.x or 3.2.x",
            pairs.Single(pair => pair.Diagnostic.Id == "OPENAPIVersionMissing").Diagnostic.Message);
    }

    /// <summary>
    /// Every rule, built with the data it would carry: the id and the severity are literals in
    /// <see cref="LintFinding.Match"/>, so a default value is enough to read the rule's identity.
    /// </summary>
    private static IReadOnlyList<LintFinding> Cases() =>
        typeof(LintFinding).Assembly
            .GetTypes()
            .Where(static type => type.IsSubclassOf(typeof(LintFinding)) && !type.IsAbstract)
            .OrderBy(static type => type.Name, StringComparer.Ordinal)
            .Select(type => (LintFinding)type.GetConstructors().Single().Invoke(Arguments(type)))
            .ToList();

    private static object?[] Arguments(Type type) =>
        type.GetConstructors()
            .Single()
            .GetParameters()
            .Select(static parameter => Value(parameter.ParameterType))
            .ToArray();

    /// <summary>A value of the parameter's type that no rule reads: an empty string, list or struct.</summary>
    private static object? Value(Type type)
    {
        if (type == typeof(string))
        {
            return string.Empty;
        }

        if (type.IsArray)
        {
            return Array.CreateInstance(type.GetElementType()!, 0);
        }

        if (type.IsGenericType && type.GetGenericArguments().Length == 1)
        {
            return Array.CreateInstance(type.GetGenericArguments()[0], 0);
        }

        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }
}