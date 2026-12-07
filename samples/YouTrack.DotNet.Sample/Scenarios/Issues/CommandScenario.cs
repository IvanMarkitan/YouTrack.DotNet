using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class CommandScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Apply a YouTrack command to a probe issue; illegal transitions are data, not HTTP errors.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var query = Environment.GetEnvironmentVariable("YOUTRACK_COMMAND")?.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            query = "State Fixed";
        }

        var issue = await context.CreateProbeIssueAsync("Command target for the sample");

        try
        {
            var result = (await context.Api.PostCommandsAsync(
                new CommandListRequest
                {
                    Query = query,
                    Issues = [new Issue { Id = issue.Id }],
                    Silent = true,
                },
                fields: "$type,commands(description,error),issues(id,idReadable)",
                cancellationToken: context.CancellationToken)).Data;

            foreach (var command in result.Commands ?? [])
            {
                context.WriteLine($"  {command.Description}{(command.Error == true ? " (error)" : string.Empty)}");
            }

            context.WriteLine($"  ran '{query}' on {issue.IdReadable}");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, cancellationToken: context.CancellationToken));
        }
    }
}