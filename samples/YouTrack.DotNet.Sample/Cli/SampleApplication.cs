using YouTrack.DotNet.Sample.Scenarios;

namespace YouTrack.DotNet.Sample.Cli;

/// <summary>
/// The whole flow of the sample: decide what the command line asks for, then list, explain or run.
/// The writers are injected, so the decisions are testable without touching the console.
/// </summary>
public sealed class SampleApplication(string[] arguments, TextWriter output, TextWriter error)
{
    /// <summary>An application driven by a selection passed in code instead of by a command line.</summary>
    public SampleApplication(TextWriter output, TextWriter error)
        : this([], output, error)
    {
    }

    /// <summary>Runs the command line the constructor received.</summary>
    public Task<int> RunAsync() =>
        SampleOptions.TryParse(arguments, out var options, out var problem)
            ? RunAsync(options)
            : Task.FromResult(Fail(problem, SampleExitCode.Usage));

    /// <summary>
    /// Runs the scenarios the <paramref name="options"/> select, which is how <c>Program</c> starts
    /// a scenario from code when it is given no arguments.
    /// </summary>
    /// <param name="options">
    /// What to run: one scenario, one group or the whole catalog, and whether to skip the writes.
    /// </param>
    /// <param name="settings">Where to connect and as whom; read from the environment when omitted.</param>
    /// <returns>One of the <see cref="SampleExitCode"/> values.</returns>
    public async Task<int> RunAsync(SampleOptions options, SampleSettings? settings = null)
    {
        switch (options.Mode)
        {
            case SampleMode.Help:
                SampleOptions.PrintUsage(output);
                return SampleExitCode.Success;

            case SampleMode.Catalog:
                ScenarioListing.Print(ScenarioCatalog.All, output);
                return SampleExitCode.Success;
        }

        var selected = options.Select(ScenarioCatalog.All);
        if (selected.Count == 0)
        {
            error.WriteLine("No scenario matched the selection.");
            SampleOptions.PrintUsage(error);
            return SampleExitCode.Usage;
        }

        if (settings is null)
        {
            if (!SampleSettings.TryRead(options.Project, out settings, out var problem))
            {
                return Fail(problem, SampleExitCode.Usage);
            }
        }

        await using var client = SampleClient.Connect(settings);
        using var cancellation = CancelOnCtrlC();

        var report = await new ScenarioRunner(client.Api, settings, output, error, cancellation.Token)
            .RunAsync(selected);

        output.WriteLine($"{report.Succeeded} of {report.Ran} scenario(s) succeeded.");
        return report.ExitCode;
    }

    private static CancellationTokenSource CancelOnCtrlC()
    {
        var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        return cancellation;
    }

    private int Fail(string message, int exitCode)
    {
        error.WriteLine(message);
        return exitCode;
    }
}