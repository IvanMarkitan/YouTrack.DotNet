using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.WorkItems;

public sealed class ByAuthorScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Report the token owner's logged work in the scratch project.";

    public override async Task RunAsync(SampleContext context)
    {
        var me = (await context.Api.GetUsersMeAsync(
            fields: "id,login",
            cancellationToken: context.CancellationToken)).Data;

        var items = (await context.Api.GetWorkItemsAsync(
            new GetWorkItemsParameters
            {
                Query = $"project: {context.ProjectShortName}",
                Author = me.Login,
                Fields = "id,text,date,duration(minutes)",
                Top = 20,
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {items.Count} work item(s) by {me.Login}");
        foreach (var item in items.Take(5))
        {
            context.WriteLine($"  {item.Duration?.Minutes} min  {item.Text}");
        }
    }
}