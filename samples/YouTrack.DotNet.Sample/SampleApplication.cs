namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>
/// The whole flow of the sample: decide what the command line asks for, then list, explain or run.
/// The writers are injected, so the decisions are testable without touching the console.
/// </summary>
public sealed class SampleApplication(string[] arguments, TextWriter output, TextWriter error)
{
    public async Task<int> RunAsync()
    {
        if (!SampleOptions.TryParse(arguments, out var options, out var problem))
        {
            return Fail(problem, SampleExitCode.Usage);
        }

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

        if (!SampleSettings.TryRead(out var settings, out problem))
        {
            return Fail(problem, SampleExitCode.Usage);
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