namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class ActivitiesPageScenario : ISampleScenario
{
    public string Name => "activities.page";

    public string Group => "Activities page";

    public string Description => "Read one page of the cursor-based activity feed.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var page = await context.Api.GetActivitiesPageAsync(
            categories: "IssueCreatedCategory,CommentsCategory",
            fields: "id,afterCursor,hasAfter,activities(id,timestamp)",
            cancellationToken: context.CancellationToken);

        context.WriteLine(
            $"  {page.Activities?.Count ?? 0} item(s), hasAfter={page.HasAfter}, after={page.AfterCursor}");
    }
}