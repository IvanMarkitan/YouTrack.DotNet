namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class WorkItemReportScenario : ISampleScenario
{
    public string Name => "work-items.report";

    public string Group => "Work items";

    public string Description => "Report logged work across a project.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var items = await context.Api.GetWorkItemsAsync(
            query: $"project: {context.ProjectShortName}",
            fields: "id,text,date,duration(minutes),author(login)",
            top: 20,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {items.Count} work item(s)");
        foreach (var item in items.Take(10))
        {
            context.WriteLine($"  {item.Duration?.Minutes} min  {item.Author?.Login}  {item.Text}");
        }
    }
}