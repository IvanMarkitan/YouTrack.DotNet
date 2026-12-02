using YouTrack.DotNet;
using YouTrack.DotNet.Sample.Scenarios;

namespace YouTrack.DotNet.Sample.Cli;

/// <summary>What a run attempted and how much of it failed; the exit code is derived, not stored.</summary>
public readonly record struct ScenarioReport(int Ran, int Failed)
{
    public int Succeeded => Ran - Failed;

    public int ExitCode => Failed == 0 ? SampleExitCode.Success : SampleExitCode.Failed;
}

/// <summary>
/// Runs the selection one scenario at a time, prints each transcript and reports the counts
/// the closing line and the exit code are made of.
/// </summary>
public sealed class ScenarioRunner
{
    private readonly SampleContext _context;
    private readonly TextWriter _output;
    private readonly TextWriter _error;

    public ScenarioRunner(
        IYouTrackApi api,
        SampleSettings settings,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        _context = new SampleContext(api, output, settings.ProjectShortName, cancellationToken);
        _output = output;
        _error = error;
    }

    public async Task<ScenarioReport> RunAsync(IReadOnlyList<ISampleScenario> scenarios)
    {
        var ran = 0;
        var failed = 0;

        foreach (var scenario in scenarios)
        {
            ran++;

            _output.WriteLine($"> {scenario.Name}  ({scenario.Group}, {(scenario.IsMutating ? "writes" : "reads")})");
            _output.WriteLine($"  {scenario.Description}");

            switch (await RunOneAsync(scenario))
            {
                case Outcome.Cancelled:
                    return new ScenarioReport(ran, failed + 1);
                case Outcome.Failed:
                    failed++;
                    break;
                default:
                    _output.WriteLine("  done");
                    break;
            }

            _output.WriteLine();
        }

        return new ScenarioReport(ran, failed);
    }

    private async Task<Outcome> RunOneAsync(ISampleScenario scenario)
    {
        try
        {
            await scenario.RunAsync(_context);
            return Outcome.Succeeded;
        }
        catch (OperationCanceledException)
        {
            _error.WriteLine("  cancelled");
            return Outcome.Cancelled;
        }
        catch (YouTrackApiException exception)
        {
            _error.WriteLine($"  failed: {(int)exception.StatusCode} {exception.StatusCode} - {exception.ResponseBody}");
            return Outcome.Failed;
        }
        catch (Exception exception)
        {
            _error.WriteLine($"  failed: {exception.GetType().Name}: {exception.Message}");
            return Outcome.Failed;
        }
    }

    private enum Outcome
    {
        Succeeded,
        Failed,
        Cancelled,
    }
}