namespace YouTrack.DotNet.Sample.Scenarios.Groups;

internal static class ScenarioGroup
{
    public const string Name = "User groups";
    public const string Prefix = "groups";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new MembersScenario(),
        new OwnUsersScenario(),
    ];
}