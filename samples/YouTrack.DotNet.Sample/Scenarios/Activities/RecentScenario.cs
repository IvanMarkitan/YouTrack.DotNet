using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Activities;

public sealed class RecentScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read the newest entries of the global activity stream.";

    public override async Task RunAsync(SampleContext context)
    {
        var items = (await context.Api.GetActivitiesAsync(
            new GetActivitiesParameters
            {
                Categories = "IssueCreatedCategory,CommentsCategory",
                Fields = "id,timestamp,author(login)",
                Top = 10,
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {items.Count} activity item(s)");
        foreach (var item in items.Take(5))
        {
            context.WriteLine($"  {item.Id}  {item.Author?.Login}  {item.Timestamp}");
        }
    }
}