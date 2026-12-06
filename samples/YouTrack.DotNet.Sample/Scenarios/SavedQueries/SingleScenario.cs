namespace YouTrack.DotNet.Sample.Scenarios.SavedQueries;

public sealed class SingleScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one saved search by its id.";

    public override async Task RunAsync(SampleContext context)
    {
        var queries = (await context.Api.GetSavedQueriesAsync(
            fields: "id,name",
            top: 1,
            cancellationToken: context.CancellationToken)).Data;

        var first = queries.FirstOrDefault();
        if (first is null)
        {
            context.WriteLine("  no saved queries to read");
            return;
        }

        var query = (await context.Api.GetSavedQueriesByIdAsync(
            first.Id!,
            fields: "id,name,query",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {query.Name}: {query.Query}");
    }
}