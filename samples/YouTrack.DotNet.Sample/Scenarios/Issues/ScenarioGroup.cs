namespace YouTrack.DotNet.Sample.Scenarios.Issues;

internal static class ScenarioGroup
{
    public const string Name = "Issues";
    public const string Prefix = "issues";

    public static IReadOnlyList<ISampleScenario> Scenarios { get; } =
    [
        new SearchScenario(),
        new ReadScenario(),
        new PageScenario(),
        new CreateScenario(),
        new CommentScenario(),
        new AttachmentScenario(),
        new CommandScenario(),
        new LinkScenario(),
        new CustomFieldsScenario(),
        new WorkItemScenario(),
    ];
}