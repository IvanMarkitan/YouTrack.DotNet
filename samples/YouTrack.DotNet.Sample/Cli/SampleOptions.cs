using System.Diagnostics.CodeAnalysis;
using YouTrack.DotNet.Sample.Scenarios;

namespace YouTrack.DotNet.Sample.Cli;

/// <summary>What the command line asks for, once parsed.</summary>
public enum SampleMode
{
    /// <summary>Run the selected scenarios.</summary>
    Run,

    /// <summary>Print the usage text and the examples.</summary>
    Help,

    /// <summary>Print the scenario table and the examples.</summary>
    Catalog,
}

/// <summary>The command line accepted by the sample.</summary>
public sealed class SampleOptions
{
    public bool ListOnly { get; init; }

    public bool ShowHelp { get; init; }

    public bool ReadOnly { get; init; }

    public bool All { get; init; }

    public string? Group { get; init; }

    public string? Scenario { get; init; }

    /// <summary>The scratch project for this run, overriding <c>YOUTRACK_PROJECT</c>.</summary>
    public string? Project { get; init; }

    public bool HasSelection => All || Group is not null || Scenario is not null;

    /// <summary>Whether there is nothing to run: <c>--list</c>, or no selection and no read-only sweep.</summary>
    public bool WantsCatalog => ListOnly || (!HasSelection && !ReadOnly);

    /// <summary>The single decision the entry point switches on.</summary>
    public SampleMode Mode => ShowHelp ? SampleMode.Help : WantsCatalog ? SampleMode.Catalog : SampleMode.Run;

    /// <summary>Selects one scenario by its selector, for example <c>issues.search</c>.</summary>
    public static SampleOptions For(string scenario, bool readOnly = false) =>
        new() { Scenario = scenario, ReadOnly = readOnly };

    /// <summary>Names the scratch project of a selection written in code, as <c>--project</c> would.</summary>
    public SampleOptions WithProject(string project) =>
        new()
        {
            ListOnly = ListOnly,
            ShowHelp = ShowHelp,
            ReadOnly = ReadOnly,
            All = All,
            Group = Group,
            Scenario = Scenario,
            Project = project,
        };

    /// <summary>Selects every scenario of one resource group, for example <c>Issues</c>.</summary>
    public static SampleOptions ForGroup(string group, bool readOnly = false) =>
        new() { Group = group, ReadOnly = readOnly };

    /// <summary>Selects the whole catalog.</summary>
    public static SampleOptions Every(bool readOnly = false) =>
        new() { All = true, ReadOnly = readOnly };

    /// <summary>
    /// Parses the command line without throwing, so the caller has one place to print the problem.
    /// </summary>
    public static bool TryParse(
        IReadOnlyList<string> arguments,
        [NotNullWhen(true)] out SampleOptions? options,
        [NotNullWhen(false)] out string? problem)
    {
        try
        {
            options = Parse(arguments);
            problem = null;
            return true;
        }
        catch (ArgumentException exception)
        {
            options = null;
            problem = exception.Message;
            return false;
        }
    }

    public static SampleOptions Parse(IReadOnlyList<string> arguments)
    {
        var listOnly = false;
        var showHelp = false;
        var readOnly = false;
        var all = false;
        string? group = null;
        string? scenario = null;
        string? project = null;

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
                case "--project":
                    project = Next(arguments, ref index, "--project");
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
            Project = project,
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

    public static void PrintUsage(TextWriter output)
    {
        output.WriteLine("""
            Usage: dotnet run --project samples/YouTrack.DotNet.Sample -- [options]

              --list                 List every scenario
              --all                  Run every selected scenario
              --group <name>         Run the scenarios of one resource group, for example Issues
              --scenario <name>      Run one scenario, for example issues.search
              --project <name>       Short name of the scratch project; overrides YOUTRACK_PROJECT
              --read-only            Skip scenarios that create, change or delete data
              --help                 Show this text

            Environment:
              YOUTRACK_TOKEN         Permanent token; required to run scenarios
              YOUTRACK_URL           Server root or API root (default: YouTrackClient.DefaultBaseUrl)
              YOUTRACK_PROJECT       Short name of the scratch project (default: DEMO)
              YOUTRACK_COMMAND       Command text used by issues.command (default: State Fixed)
            """);

        output.WriteLine();
        PrintExamples(output);
    }

    /// <summary>The example invocations shared by the usage text and the catalog listing.</summary>
    public static void PrintExamples(TextWriter output)
    {
        output.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --all");
        output.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --group Issues");
        output.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --scenario issues.search");
        output.WriteLine("  dotnet run --project samples/YouTrack.DotNet.Sample -- --read-only");
    }

    private static string Next(IReadOnlyList<string> arguments, ref int index, string option)
    {
        index++;
        return index < arguments.Count
            ? arguments[index]
            : throw new ArgumentException($"{option} needs a value.");
    }
}
