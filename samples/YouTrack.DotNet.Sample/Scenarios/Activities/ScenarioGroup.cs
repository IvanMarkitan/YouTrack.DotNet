namespace YouTrack.DotNet.Sample.Scenarios.Activities;

internal static class ScenarioGroup
{
    public const string Name = "Activities";
    public const string Prefix = "activities";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new RecentScenario(),
        new SingleScenario(),
        new FilteredScenario(),
    ];
}