using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Commands;

public sealed class ParseAssigneeScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Complete an 'assignee me' command without running it.";

    public override async Task RunAsync(SampleContext context)
    {
        var issueId = await context.AnyIssueIdAsync();

        var result = (await context.Api.PostCommandsAssistAsync(
            new CommandListRequest
            {
                Query = "assignee me",
                Caret = 11,
                Issues = [new Issue { Id = issueId }],
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} suggestion(s) for 'assignee me'");
    }
}