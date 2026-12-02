namespace YouTrack.DotNet.Sample.Scenarios.SavedQueries;

internal static class ScenarioGroup
{
    public const string Name = "Saved queries";
    public const string Prefix = "saved-queries";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new SingleScenario(),
        new CreateScenario(),
    ];
}