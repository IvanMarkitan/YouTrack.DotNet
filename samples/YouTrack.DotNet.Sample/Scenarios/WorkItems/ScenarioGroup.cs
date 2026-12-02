namespace YouTrack.DotNet.Sample.Scenarios.WorkItems;

internal static class ScenarioGroup
{
    public const string Name = "Work items";
    public const string Prefix = "work-items";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ReportScenario(),
        new SingleScenario(),
        new ByAuthorScenario(),
    ];
}