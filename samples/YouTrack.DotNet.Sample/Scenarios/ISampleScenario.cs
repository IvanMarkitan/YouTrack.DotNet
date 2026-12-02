namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>
/// One runnable use case. A scenario prints what it does and needs nothing beyond the
/// client, so the same code runs against a real YouTrack server and against a stubbed
/// <see cref="HttpMessageHandler"/> in the test suite.
/// </summary>
public interface ISampleScenario
{
    /// <summary>The stable selector used by <c>--scenario</c>, for example <c>issues.create</c>.</summary>
    string Name { get; }

    /// <summary>The resource group the scenario belongs to, for example <c>Issues</c>.</summary>
    string Group { get; }

    /// <summary>A one-line description shown by <c>--list</c> and in the guide.</summary>
    string Description { get; }

    /// <summary>Whether the scenario creates or changes data that a read-only run must skip.</summary>
    bool IsMutating { get; }

    /// <summary>Runs the scenario, writing a short transcript to <see cref="SampleContext.Output"/>.</summary>
    Task RunAsync(SampleContext context);
}