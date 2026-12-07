using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Commands;

public sealed class ParseStateScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Complete a partial state command with the caret at the end.";

    public override async Task RunAsync(SampleContext context)
    {
        var issueId = await context.AnyIssueIdAsync();

        var result = (await context.Api.PostCommandsAssistAsync(
            new CommandListRequest
            {
                Query = "State ",
                Caret = 6,
                Issues = [new Issue { Id = issueId }],
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} state suggestion(s)");
    }
}