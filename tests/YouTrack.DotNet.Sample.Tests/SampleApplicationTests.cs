using YouTrack.DotNet.Sample.Cli;

namespace YouTrack.DotNet.Sample.Tests;

public sealed class SampleApplicationTests
{
    [Fact]
    public async Task RunAsync_PrintsTheUsageForHelp()
    {
        var (exitCode, output, error) = await Run("--help");

        Assert.Equal(SampleExitCode.Success, exitCode);
        Assert.Contains("Usage: dotnet run", output);
        Assert.Contains("--scenario <name>", output);
        Assert.Contains("--project <name>", output);
        Assert.Empty(error);
    }

    [Fact]
    public async Task RunAsync_AcceptsASelectionBuiltInCode()
    {
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await new SampleApplication(output, error)
            .RunAsync(new SampleOptions { ShowHelp = true });

        Assert.Equal(SampleExitCode.Success, exitCode);
        Assert.Contains("Usage: dotnet run", output.ToString());
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task RunAsync_AcceptsAProjectOnTheCommandLine()
    {
        var (exitCode, output, error) = await Run("--project", "ABC", "--list");

        Assert.Equal(SampleExitCode.Success, exitCode);
        Assert.Contains("61 scenario(s) across 18 group(s).", output);
        Assert.Empty(error);
    }

    [Fact]
    public async Task RunAsync_RejectsAProjectWithoutAValue()
    {
        var (exitCode, _, error) = await Run("--project");

        Assert.Equal(SampleExitCode.Usage, exitCode);
        Assert.Contains("--project needs a value.", error);
    }

    [Fact]
    public async Task RunAsync_PrintsTheCatalogWhenNothingIsSelected()
    {
        var (exitCode, output, error) = await Run();

        Assert.Equal(SampleExitCode.Success, exitCode);
        Assert.Contains("61 scenario(s) across 18 group(s).", output);
        Assert.Empty(error);
    }

    [Fact]
    public async Task RunAsync_RejectsAnUnknownArgument()
    {
        var (exitCode, output, error) = await Run("--bogus");

        Assert.Equal(SampleExitCode.Usage, exitCode);
        Assert.Contains("Unknown argument '--bogus'", error);
        Assert.Empty(output);
    }

    [Fact]
    public async Task RunAsync_RejectsASelectionThatMatchesNothing()
    {
        var (exitCode, output, error) = await Run("--scenario", "nope.nope");

        Assert.Equal(SampleExitCode.Usage, exitCode);
        Assert.Contains("No scenario matched the selection.", error);
        Assert.Contains("Usage: dotnet run", error);
        Assert.Empty(output);
    }

    private static async Task<(int ExitCode, string Output, string Error)> Run(params string[] arguments)
    {
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = await new SampleApplication(arguments, output, error).RunAsync();

        return (exitCode, output.ToString(), error.ToString());
    }
}
