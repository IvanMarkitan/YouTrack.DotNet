using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.ActivitiesPage;

public sealed class CursorScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Follow afterCursor to read the next page of the activity feed.";

    public override async Task RunAsync(SampleContext context)
    {
        var first = (await context.Api.GetActivitiesPageAsync(
            new GetActivitiesPageParameters
            {
                Categories = "IssueCreatedCategory,CommentsCategory",
                Fields = "id,afterCursor,hasAfter,activities(id)",
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  page 1: {first.Activities?.Count ?? 0} item(s), hasAfter={first.HasAfter}");

        if (first.HasAfter != true || string.IsNullOrEmpty(first.AfterCursor))
        {
            context.WriteLine("  there is no next page");
            return;
        }

        var second = (await context.Api.GetActivitiesPageAsync(
            new GetActivitiesPageParameters
            {
                Categories = "IssueCreatedCategory,CommentsCategory",
                Cursor = first.AfterCursor,
                Fields = "id,afterCursor,hasAfter,activities(id)",
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  page 2: {second.Activities?.Count ?? 0} item(s), hasAfter={second.HasAfter}");
    }
}