namespace YouTrack.DotNet.Sample.Scenarios.Search;

internal static class ScenarioGroup
{
    public const string Name = "Search";
    public const string Prefix = "search";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new AssistScenario(),
        new AssistCommandScenario(),
        new AssistProjectScenario(),
    ];
}