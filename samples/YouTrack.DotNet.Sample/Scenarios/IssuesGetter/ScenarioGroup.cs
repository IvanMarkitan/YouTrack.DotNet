namespace YouTrack.DotNet.Sample.Scenarios.IssuesGetter;

internal static class ScenarioGroup
{
    public const string Name = "Issues getter";

    // Shares the "issues" prefix: IssuesGetter/CountScenario.cs is issues.count.
    public const string Prefix = "issues";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new CountScenario(),
        new CountFolderScenario(),
        new CountQueryScenario(),
    ];
}