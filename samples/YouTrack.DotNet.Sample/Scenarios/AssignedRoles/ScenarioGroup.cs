namespace YouTrack.DotNet.Sample.Scenarios.AssignedRoles;

internal static class ScenarioGroup
{
    public const string Name = "Assigned roles";
    public const string Prefix = "assigned-roles";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new SingleScenario(),
        new PermissionsScenario(),
    ];
}