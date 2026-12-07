using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class WorkItemScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Log work on a probe issue through its time-tracking sub-resource.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync("Work item target for the sample");

        try
        {
            var workItem = (await context.Api.PostIssuesByIdTimeTrackingWorkItemsAsync(
                issue.Id!,
                new IssueWorkItemRequest
                {
                    Text = "Investigated by the YouTrack.DotNet sample.",
                    Duration = new DurationValue { Minutes = 30 },
                    Date = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                },
                fields: "$type,id,text,date,duration(minutes,presentation)",
                cancellationToken: context.CancellationToken)).Data;

            context.WriteLine($"  logged {workItem.Duration?.Minutes} minute(s) on {issue.IdReadable}");

            await context.Api.DeleteIssuesByIdTimeTrackingWorkItemsByIssueWorkItemIdAsync(
                issue.Id!,
                workItem.Id!,
                cancellationToken: context.CancellationToken);
            context.WriteLine("  work item deleted");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, cancellationToken: context.CancellationToken));
        }
    }
}