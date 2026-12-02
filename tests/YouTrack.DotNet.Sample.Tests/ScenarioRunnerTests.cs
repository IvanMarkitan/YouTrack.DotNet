using YouTrack.DotNet;
using YouTrack.DotNet.Sample.Cli;
using YouTrack.DotNet.Sample.Scenarios;

namespace YouTrack.DotNet.Sample.Tests;

public sealed class ScenarioRunnerTests
{
    private static readonly Uri ApiRoot = new("https://example.test/api/");

    [Fact]
    public async Task RunAsync_ReportsAScenarioThatSucceeds()
    {
        var track = Fixtures.Load("users.me");
        using var http = new HttpClient(track.Handler) { BaseAddress = ApiRoot };
        using var client = new YouTrackClient(http);

        var output = new StringWriter();
        var error = new StringWriter();

        var report = await Runner(client, output, error)
            .RunAsync([ScenarioCatalog.All.Single(scenario => scenario.Name == "users.me")]);

        Assert.Equal(new ScenarioReport(1, 0), report);
        Assert.Equal(0, report.ExitCode);
        Assert.Contains("> users.me", output.ToString());
        Assert.Contains("  done", output.ToString());
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task RunAsync_ReportsAFailureAndExitsNonZero()
    {
        using var http = new HttpClient { BaseAddress = ApiRoot };
        using var client = new YouTrackClient(http);

        var output = new StringWriter();
        var error = new StringWriter();

        var report = await Runner(client, output, error).RunAsync([new ThrowingScenario()]);

        Assert.Equal(new ScenarioReport(1, 1), report);
        Assert.Equal(1, report.ExitCode);
        Assert.Contains("failed: InvalidOperationException: boom", error.ToString());
    }

    [Fact]
    public async Task RunAsync_StopsAtTheFirstCancellation()
    {
        using var http = new HttpClient { BaseAddress = ApiRoot };
        using var client = new YouTrackClient(http);

        var output = new StringWriter();
        var error = new StringWriter();

        var report = await Runner(client, output, error)
            .RunAsync([new CancellingScenario(), new ThrowingScenario()]);

        Assert.Equal(new ScenarioReport(1, 1), report);
        Assert.Contains("cancelled", error.ToString());
        Assert.DoesNotContain("boom", error.ToString());
    }

    private static ScenarioRunner Runner(IYouTrackApi api, TextWriter output, TextWriter error) =>
        new(api, new SampleSettings(ApiRoot, "token", "DEMO"), output, error, CancellationToken.None);

    private sealed class ThrowingScenario : ISampleScenario
    {
        public string Name => "fake.throwing";

        public string Group => "Fake";

        public string Description => "Always fails.";

        public bool IsMutating => false;

        public Task RunAsync(SampleContext context) => throw new InvalidOperationException("boom");
    }

    private sealed class CancellingScenario : ISampleScenario
    {
        public string Name => "fake.cancelling";

        public string Group => "Fake";

        public string Description => "Cancels the run.";

        public bool IsMutating => false;

        public Task RunAsync(SampleContext context) => throw new OperationCanceledException();
    }
}