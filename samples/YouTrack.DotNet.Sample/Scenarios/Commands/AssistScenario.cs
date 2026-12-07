using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Commands;

public sealed class AssistScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Ask the server to complete a command without running it.";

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

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} suggestion(s) for 'State '");
    }
}