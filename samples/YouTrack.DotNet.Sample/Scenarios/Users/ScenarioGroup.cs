namespace YouTrack.DotNet.Sample.Scenarios.Users;

internal static class ScenarioGroup
{
    public const string Name = "Users";
    public const string Prefix = "users";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new MeScenario(),
        new ListScenario(),
        new SavedQueriesScenario(),
    ];
}