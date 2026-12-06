namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class CreateScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Create an issue and delete the probe again.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync(
            $"Created by the YouTrack.DotNet sample at {DateTimeOffset.UtcNow:u}");

        try
        {
            context.WriteLine($"  created {issue.IdReadable} ({issue.Id})");

            var reread = (await context.Api.GetIssuesByIdAsync(
                issue.Id!,
                fields: "$type,id,idReadable,summary",
                cancellationToken: context.CancellationToken)).Data;

            context.WriteLine($"  read back: {reread.Summary}");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, cancellationToken: context.CancellationToken));
            context.WriteLine("  probe issue deleted");
        }
    }
}