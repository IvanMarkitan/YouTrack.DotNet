using YouTrack.DotNet.Sample.Cli;

namespace YouTrack.DotNet.Sample;

/// <summary>
/// The console entry point of the sample. A command line is handed to
/// <see cref="SampleApplication"/> as it stands; with no arguments the selection written in
/// <see cref="Main"/> runs instead, so a scenario can be started from the IDE.
/// </summary>
public static class Program
{
    /// <summary>Runs the sample and returns the code the shell should see.</summary>
    /// <param name="arguments">
    /// The command line without the program name: <c>--list</c>, <c>--all</c>,
    /// <c>--group &lt;name&gt;</c>, <c>--scenario &lt;name&gt;</c>, <c>--project &lt;name&gt;</c>,
    /// <c>--read-only</c> or <c>--help</c>. An empty list runs the selection written below.
    /// </param>
    /// <returns>
    /// <see cref="SampleExitCode.Success"/> when the help, the catalog or every selected scenario
    /// succeeded, <see cref="SampleExitCode.Failed"/> when a scenario failed, and
    /// <see cref="SampleExitCode.Usage"/> when the arguments or the environment cannot be acted on.
    /// </returns>
    public static Task<int> Main(string[] arguments)
    {
        if (arguments.Length > 0)
        {
            return new SampleApplication(arguments, Console.Out, Console.Error).RunAsync();
        }

        // No arguments: run this selection, the convenient way to start a scenario from the IDE.
        // SampleOptions.ForGroup("Issues") and SampleOptions.Every() select more; each factory
        // takes readOnly: true. WithProject names the scratch project as --project would; without
        // it YOUTRACK_PROJECT decides, then DEMO. Any argument hands the decision back to the
        // command line.
        return new SampleApplication(Console.Out, Console.Error)
            .RunAsync(SampleOptions.ForGroup("Issues").WithProject("DEMO"));
    }
}
