using System.Runtime.CompilerServices;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// The core's README names, per OpenAPI family, what the generator still lacks, which qualifies the
/// claim that it reads 3.0 through 3.2 rather than asserting it. Those three lines have to be the set
/// of families the reader accepts: a family added to or dropped from the reader fails here until the
/// section moves with it.
/// </summary>
public sealed class VersionCoverageTests
{
    private static readonly string[] Families = ["3.0", "3.1", "3.2"];

    [Fact]
    public void Versions_DocumentsEveryFamilyTheReaderAccepts()
    {
        foreach (var family in Families)
        {
            Assert.True(
                SpecDocument.IsSupportedVersion(family + ".0"),
                family + " is documented but not accepted");
        }

        Assert.False(SpecDocument.IsSupportedVersion("3.3.0"));

        var readme = File.ReadAllLines(Path.Combine(Root(), "tools", "OpenApiDotNetCodeGen", "README.md"));
        Assert.Contains("## Versions", readme);

        var documented = readme
            .Where(static line => line.StartsWith("* **3.", StringComparison.Ordinal))
            .Select(static line => line[4..line.IndexOf("**", 4, StringComparison.Ordinal)])
            .ToArray();

        Assert.Equal(Families, documented);
    }

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}