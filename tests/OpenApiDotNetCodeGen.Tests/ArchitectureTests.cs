using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Guards where a decision is made: an emitter reads the plan, and the run settles the hoisted
/// defaults once rather than letting each emitter name them again.
/// </summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void NoEmitterTakesTheDocument()
    {
        var offenders = Core("Emitting")
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"\bSpec\b"))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheDefaultsAreNamedOncePerRun()
    {
        var callers = Core()
            .Where(path => File.ReadAllText(path).Contains("ParameterDefaults.For(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Equal(["DocumentPlan.cs"], callers);
    }

    /// <summary>The core's source files, optionally narrowed to one folder of it.</summary>
    private static IEnumerable<string> Core(params string[] folders) =>
        Directory
            .EnumerateFiles(
                Path.Combine([Root(), "tools", "OpenApiDotNetCodeGen", .. folders]),
                "*.cs",
                SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal));

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}
