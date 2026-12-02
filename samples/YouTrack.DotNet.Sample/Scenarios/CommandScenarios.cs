using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class CommandAssistScenario : ISampleScenario
{
    public string Name => "commands.assist";

    public string Group => "Commands";

    public string Description => "Ask the server to complete a command without running it.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var issueId = await context.AnyIssueIdAsync();

        var result = await context.Api.PostCommandsAssistAsync(
            new CommandList
            {
                Query = "State ",
                Caret = 6,
                Issues = [new Issue { Id = issueId }],
            },
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {result.Suggestions?.Count ?? 0} suggestion(s) for 'State '");
    }
}