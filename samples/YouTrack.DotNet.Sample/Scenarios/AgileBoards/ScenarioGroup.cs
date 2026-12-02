namespace YouTrack.DotNet.Sample.Scenarios.AgileBoards;

internal static class ScenarioGroup
{
    public const string Name = "Agile boards";
    public const string Prefix = "agiles";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new BoardsScenario(),
        new BoardScenario(),
        new SprintsScenario(),
    ];
}