using YouTrack.DotNet;
using YouTrack.DotNet.Sample.Scenarios;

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
}