namespace YouTrack.DotNet.Sample.Scenarios.Articles;

internal static class ScenarioGroup
{
    public const string Name = "Knowledge base articles";
    public const string Prefix = "articles";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new ListScenario(),
        new ReadScenario(),
        new CommentsScenario(),
    ];
}