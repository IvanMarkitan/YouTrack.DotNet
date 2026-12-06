using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.WorkItems;

public sealed class SingleScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one work item by its id.";

    public override async Task RunAsync(SampleContext context)
    {
        var items = (await context.Api.GetWorkItemsAsync(
            new GetWorkItemsParameters
            {
                Query = $"project: {context.ProjectShortName}",
                Fields = "id",
                Top = 1,
            },
            cancellationToken: context.CancellationToken)).Data;

        var first = items.FirstOrDefault();
        if (first is null)
        {
            context.WriteLine("  no work items to read");
            return;
        }

        var workItem = (await context.Api.GetWorkItemsByIdAsync(
            first.Id!,
            fields: "id,text,date,duration(minutes),author(login)",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine(
            $"  {workItem.Duration?.Minutes} min  {workItem.Author?.Login}  {workItem.Text}");
    }
}