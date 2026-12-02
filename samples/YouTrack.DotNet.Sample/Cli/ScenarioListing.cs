using YouTrack.DotNet.Sample.Scenarios;

namespace YouTrack.DotNet.Sample.Cli;

/// <summary>The <c>--list</c> output: every selector with its mode and description.</summary>
public static class ScenarioListing
{
    public static void Print(IReadOnlyList<ISampleScenario> scenarios, TextWriter output)
    {
        output.WriteLine("YouTrack.DotNet sample scenarios");
        output.WriteLine();

        var width = scenarios.Max(scenario => scenario.Name.Length);
        foreach (var scenario in scenarios)
        {
            var mode = scenario.IsMutating ? "write" : "read ";
            output.WriteLine($"  {scenario.Name.PadRight(width)}  {mode}  {scenario.Description}");
        }

        output.WriteLine();
        output.WriteLine($"  {scenarios.Count} scenario(s) across {scenarios.Select(s => s.Group).Distinct().Count()} group(s).");
        output.WriteLine();
        SampleOptions.PrintExamples(output);
    }
}