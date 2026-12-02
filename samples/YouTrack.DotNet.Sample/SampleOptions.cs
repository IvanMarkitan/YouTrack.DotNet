namespace YouTrack.DotNet.Sample.Scenarios;

/// <summary>The command line accepted by the sample.</summary>
public sealed class SampleOptions
{
    public bool ListOnly { get; private init; }

    public bool ShowHelp { get; private init; }

    public bool ReadOnly { get; private init; }

    public bool All { get; private init; }

    public string? Group { get; private init; }

    public string? Scenario { get; private init; }

    public bool HasSelection => All || Group is not null || Scenario is not null;

    public static SampleOptions Parse(IReadOnlyList<string> arguments)
    {
        var listOnly = false;
        var showHelp = false;
        var readOnly = false;
        var all = false;
        string? group = null;
        string? scenario = null;

        for (var index = 0; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--list":
                    listOnly = true;
                    break;
                case "--all":
                    all = true;
                    break;
                case "--read-only":
                    readOnly = true;
                    break;
                case "--help" or "-h" or "-?":
                    showHelp = true;
                    break;
                case "--group":
                    group = Next(arguments, ref index, "--group");
                    break;
                case "--scenario":
                    scenario = Next(arguments, ref index, "--scenario");
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{arguments[index]}'. Use --help to see the accepted options.");
            }
        }

        return new SampleOptions
        {
            ListOnly = listOnly,
            ShowHelp = showHelp,
            ReadOnly = readOnly,
            All = all,
            Group = group,
            Scenario = scenario,
        };
    }

    public IReadOnlyList<ISampleScenario> Select(IReadOnlyList<ISampleScenario> scenarios)
    {
        IEnumerable<ISampleScenario> selected = scenarios;

        if (Scenario is not null)
        {
            selected = selected.Where(
                scenario => string.Equals(scenario.Name, Scenario, StringComparison.OrdinalIgnoreCase));
        }

        if (Group is not null)
        {
            selected = selected.Where(
                scenario => string.Equals(scenario.Group, Group, StringComparison.OrdinalIgnoreCase));
        }

        if (ReadOnly)
        {
            selected = selected.Where(scenario => !scenario.IsMutating);
        }

        return selected.ToList();
    }

    public static void PrintUsage()
    {
        Console.WriteLine("""
            Usage: dotnet run --project samples/YouTrack.DotNet.Sample -- [options]

              --list                 List every scenario (default when no selection is given)
              --all                  Run every selected scenario
              --group <name>         Run the scenarios of one resource group, for example Issues
              --scenario <name>      Run one scenario, for example issues.search
              --read-only            Skip scenarios that create, change or delete data
              --help                 Show this text

            Environment:
              YOUTRACK_TOKEN         Permanent token; required to run scenarios
              YOUTRACK_URL           Server root or API root (default: YouTrackClient.DefaultBaseUrl)
              YOUTRACK_PROJECT       Short name of the scratch project (default: DEMO)
              YOUTRACK_COMMAND       Command text used by issues.command (default: State Fixed)
            """);
    }

    private static string Next(IReadOnlyList<string> arguments, ref int index, string option)
    {
        index++;
        return index < arguments.Count
            ? arguments[index]
            : throw new ArgumentException($"{option} needs a value.");
    }
}