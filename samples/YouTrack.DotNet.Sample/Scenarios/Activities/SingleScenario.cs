using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Activities;

public sealed class SingleScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one activity item by the id from the feed.";

    public override async Task RunAsync(SampleContext context)
    {
        var items = (await context.Api.GetActivitiesAsync(
            new GetActivitiesParameters
            {
                Categories = "IssueCreatedCategory,CommentsCategory",
                Fields = "id",
                Top = 1,
            },
            cancellationToken: context.CancellationToken)).Data;

        var first = items.FirstOrDefault()
            ?? throw new InvalidOperationException("The activity feed is empty.");

        var activity = (await context.Api.GetActivitiesByIdAsync(
            first.Id!,
            fields: "id,timestamp,author(login),category(id)",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {activity.Id}  {activity.Author?.Login}  {activity.Timestamp}");
    }
}