using YouTrack.DotNet;
using YouTrack.DotNet.Sample.Cli;

namespace YouTrack.DotNet.Sample.Tests;

public sealed class SampleSettingsTests
{
    [Fact]
    public void NormalizeApiRoot_FallsBackToTheDefault()
    {
        Assert.Equal(YouTrackClient.DefaultBaseUrl, SampleSettings.NormalizeApiRoot(null));
        Assert.Equal(YouTrackClient.DefaultBaseUrl, SampleSettings.NormalizeApiRoot("  "));
    }

    [Theory]
    [InlineData("youtrack.example.com", "https://youtrack.example.com/api/")]
    [InlineData("https://youtrack.example.com", "https://youtrack.example.com/api/")]
    [InlineData("https://youtrack.example.com/", "https://youtrack.example.com/api/")]
    [InlineData("https://youtrack.example.com/api", "https://youtrack.example.com/api/")]
    [InlineData("https://youtrack.example.com/api/", "https://youtrack.example.com/api/")]
    [InlineData("https://youtrack.example.com/youtrack/api", "https://youtrack.example.com/youtrack/api/")]
    [InlineData(" host:8080 ", "https://host:8080/api/")]
    public void NormalizeApiRoot_ReturnsTheApiRootWithATrailingSlash(string configured, string expected)
    {
        Assert.Equal(expected, SampleSettings.NormalizeApiRoot(configured).AbsoluteUri);
    }

    [Fact]
    public void TryRead_PrefersTheProjectNamedOnTheCommandLine()
    {
        WithEnvironment(
            () =>
            {
                Assert.True(SampleSettings.TryRead("COMMANDLINE", out var settings, out _));
                Assert.Equal("COMMANDLINE", settings.ProjectShortName);
            },
            ("YOUTRACK_TOKEN", "token"),
            ("YOUTRACK_PROJECT", "ENVIRONMENT"));
    }

    [Fact]
    public void TryRead_FallsBackToTheEnvironmentProject()
    {
        WithEnvironment(
            () =>
            {
                Assert.True(SampleSettings.TryRead(null, out var settings, out _));
                Assert.Equal("ENVIRONMENT", settings.ProjectShortName);
            },
            ("YOUTRACK_TOKEN", "token"),
            ("YOUTRACK_PROJECT", "ENVIRONMENT"));
    }

    [Fact]
    public void TryRead_DefaultsTheProjectToDemo()
    {
        WithEnvironment(
            () =>
            {
                Assert.True(SampleSettings.TryRead("  ", out var settings, out _));
                Assert.Equal("DEMO", settings.ProjectShortName);
            },
            ("YOUTRACK_TOKEN", "token"),
            ("YOUTRACK_PROJECT", null));
    }

    /// <summary>Sets the variables for the duration of <paramref name="check"/> and restores them.</summary>
    private static void WithEnvironment(Action check, params (string Name, string? Value)[] variables)
    {
        var previous = variables
            .Select(variable => (variable.Name, Value: Environment.GetEnvironmentVariable(variable.Name)))
            .ToArray();

        try
        {
            foreach (var (name, value) in variables)
            {
                Environment.SetEnvironmentVariable(name, value);
            }

            check();
        }
        finally
        {
            foreach (var (name, value) in previous)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }
}
