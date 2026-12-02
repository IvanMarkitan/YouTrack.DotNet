namespace YouTrack.DotNet.Sample.Scenarios.Permissions;

internal static class ScenarioGroup
{
    public const string Name = "Permissions";
    public const string Prefix = "permissions";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new TreeScenario(),
        new PagedScenario(),
    ];
}