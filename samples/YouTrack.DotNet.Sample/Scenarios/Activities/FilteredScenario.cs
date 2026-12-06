using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Activities;

public sealed class FilteredScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Filter the activity feed to one category and one project.";

    public override async Task RunAsync(SampleContext context)
    {
        var items = (await context.Api.GetActivitiesAsync(
            new GetActivitiesParameters
            {
                Categories = "IssueCreatedCategory",
                IssueQuery = $"project: {context.ProjectShortName}",
                Fields = "id,timestamp,author(login)",
                Top = 10,
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {items.Count} issue-creation activity item(s)");
        foreach (var item in items.Take(5))
        {
            context.WriteLine($"  {item.Id}  {item.Author?.Login}  {item.Timestamp}");
        }
    }
}