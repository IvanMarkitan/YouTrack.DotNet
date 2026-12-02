namespace YouTrack.DotNet.Sample.Scenarios.Tags;

internal static class ScenarioGroup
{
    public const string Name = "Tags";
    public const string Prefix = "tags";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new AttachScenario(),
        new IssuesScenario(),
    ];
}