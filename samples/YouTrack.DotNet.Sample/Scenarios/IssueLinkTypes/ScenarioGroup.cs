namespace YouTrack.DotNet.Sample.Scenarios.IssueLinkTypes;

internal static class ScenarioGroup
{
    public const string Name = "Issue link types";
    public const string Prefix = "issue-link-types";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new SingleScenario(),
        new CreateScenario(),
    ];
}