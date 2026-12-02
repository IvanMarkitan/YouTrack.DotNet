namespace YouTrack.DotNet.Sample.Scenarios.Commands;

internal static class ScenarioGroup
{
    public const string Name = "Commands";
    public const string Prefix = "commands";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new AssistScenario(),
        new ParseAssigneeScenario(),
        new ParseStateScenario(),
    ];
}