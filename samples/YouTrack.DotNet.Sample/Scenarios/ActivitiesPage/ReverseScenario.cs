namespace YouTrack.DotNet.Sample.Scenarios.ActivitiesPage;

public sealed class ReverseScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read the activity feed oldest first with reverse=true.";

    public override async Task RunAsync(SampleContext context)
    {
        var page = await context.Api.GetActivitiesPageAsync(
            categories: "IssueCreatedCategory,CommentsCategory",
            reverse: true,
            fields: "id,hasBefore,activities(id,timestamp)",
            cancellationToken: context.CancellationToken);

        context.WriteLine(
            $"  {page.Activities?.Count ?? 0} item(s), hasBefore={page.HasBefore}");
    }
}