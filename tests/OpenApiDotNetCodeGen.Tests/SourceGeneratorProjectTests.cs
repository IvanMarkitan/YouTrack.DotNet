using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace OpenApiDotNetCodeGen.Tests;

/// <summary>
/// Pins the third tools project: the source generator builds against the core, ships its assembly
/// under <c>analyzers/dotnet/cs</c> instead of <c>lib/</c>, and the root solution builds it.
/// </summary>
public sealed class SourceGeneratorProjectTests
{
    [Fact]
    public void Project_ReferencesTheGeneratorCore()
    {
        var references = Project()
            .Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value)
            .ToList();

        Assert.Contains(@"..\OpenApiDotNetCodeGen\OpenApiDotNetCodeGen.csproj", references);
    }

    [Fact]
    public void Project_PacksAsAnAnalyzer()
    {
        var project = Project();

        Assert.Equal("true", Property(project, "IsRoslynComponent"));
        Assert.Equal("Analyzer", Property(project, "PackageType"));
        Assert.Equal("false", Property(project, "IncludeBuildOutput"));
        Assert.Equal("true", Property(project, "DevelopmentDependency"));
        Assert.Contains(
            project.Descendants("None"),
            element =>
                element.Attribute("Pack")?.Value == "true" &&
                element.Attribute("PackagePath")?.Value == "analyzers/dotnet/cs");
        Assert.Contains(
            project.Descendants("None"),
            element =>
                element.Attribute("Pack")?.Value == "true" &&
                element.Attribute("PackagePath")?.Value == "build/");
    }

    [Fact]
    public void Project_TargetsWhatTheCompilerLoads()
    {
        var project = Project();

        Assert.Equal("netstandard2.0", Property(project, "TargetFramework"));
        Assert.DoesNotContain("RS1041", Property(project, "NoWarn") ?? string.Empty);
    }

    [Fact]
    public void Core_AlsoTargetsWhatTheCompilerLoads()
    {
        var frameworks = (Property(Core(), "TargetFrameworks") ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(["net10.0", "netstandard2.0"], frameworks);
    }

    [Fact]
    public void Solution_BuildsTheProject()
    {
        var paths = XDocument
            .Load(Path.Combine(Root(), "YouTrack.DotNet.slnx"))
            .Descendants("Project")
            .Select(element => element.Attribute("Path")?.Value)
            .ToList();

        Assert.Contains(
            "tools/OpenApiDotNetCodeGen.SourceGenerator/OpenApiDotNetCodeGen.SourceGenerator.csproj",
            paths);
    }

    private static XDocument Project() =>
        XDocument.Load(Path.Combine(
            Root(),
            "tools",
            "OpenApiDotNetCodeGen.SourceGenerator",
            "OpenApiDotNetCodeGen.SourceGenerator.csproj"));

    private static XDocument Core() =>
        XDocument.Load(Path.Combine(
            Root(),
            "tools",
            "OpenApiDotNetCodeGen",
            "OpenApiDotNetCodeGen.csproj"));

    private static string? Property(XDocument project, string name) =>
        project.Descendants(name).Select(element => element.Value).FirstOrDefault();

    private static string Root([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}