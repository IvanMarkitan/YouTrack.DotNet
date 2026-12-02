namespace YouTrack.DotNet.Sample.Scenarios.ActivitiesPage;

internal static class ScenarioGroup
{
    public const string Name = "Activities page";

    // Shares the "activities" prefix: ActivitiesPage/PageScenario.cs is activities.page.
    public const string Prefix = "activities";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new PageScenario(),
        new CursorScenario(),
        new ReverseScenario(),
    ];
}