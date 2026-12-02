namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class RecentActivitiesScenario : ISampleScenario
{
    public string Name => "activities.recent";

    public string Group => "Activities";

    public string Description => "Read the newest entries of the global activity stream.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var items = await context.Api.GetActivitiesAsync(
            categories: "IssueCreatedCategory,CommentsCategory",
            fields: "id,timestamp,author(login)",
            top: 10,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {items.Count} activity item(s)");
        foreach (var item in items.Take(5))
        {
            context.WriteLine($"  {item.Id}  {item.Author?.Login}  {item.Timestamp}");
        }
    }
}