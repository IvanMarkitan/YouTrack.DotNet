namespace YouTrack.DotNet.Sample.Scenarios.SavedQueries;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the saved searches of the current user.";

    public override async Task RunAsync(SampleContext context)
    {
        var queries = (await context.Api.GetSavedQueriesAsync(
            fields: "id,name,query",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {queries.Count} saved quer(ies)");
        foreach (var query in queries.Take(10))
        {
            context.WriteLine($"  {query.Name}: {query.Query}");
        }
    }
}