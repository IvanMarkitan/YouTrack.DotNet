using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.ActivitiesPage;

public sealed class PageScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one page of the cursor-based activity feed.";

    public override async Task RunAsync(SampleContext context)
    {
        var page = (await context.Api.GetActivitiesPageAsync(
            new GetActivitiesPageParameters
            {
                Categories = "IssueCreatedCategory,CommentsCategory",
                Fields = "id,afterCursor,hasAfter,activities(id,timestamp)",
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine(
            $"  {page.Activities?.Count ?? 0} item(s), hasAfter={page.HasAfter}, after={page.AfterCursor}");
    }
}