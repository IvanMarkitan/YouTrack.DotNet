using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.WorkItems;

public sealed class ReportScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Report logged work across a project.";

    public override async Task RunAsync(SampleContext context)
    {
        var items = (await context.Api.GetWorkItemsAsync(
            new GetWorkItemsParameters
            {
                Query = $"project: {context.ProjectShortName}",
                Fields = "id,text,date,duration(minutes),author(login)",
                Top = 20,
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {items.Count} work item(s)");
        foreach (var item in items.Take(10))
        {
            context.WriteLine($"  {item.Duration?.Minutes} min  {item.Author?.Login}  {item.Text}");
        }
    }
}