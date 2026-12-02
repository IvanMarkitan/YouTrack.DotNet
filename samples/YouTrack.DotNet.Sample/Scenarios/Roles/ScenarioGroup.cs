namespace YouTrack.DotNet.Sample.Scenarios.Roles;

internal static class ScenarioGroup
{
    public const string Name = "Roles";
    public const string Prefix = "roles";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new SingleScenario(),
        new PermissionsScenario(),
    ];
}