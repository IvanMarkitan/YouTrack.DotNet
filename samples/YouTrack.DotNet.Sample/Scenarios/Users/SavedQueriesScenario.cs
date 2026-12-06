namespace YouTrack.DotNet.Sample.Scenarios.Users;

public sealed class SavedQueriesScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read another user's saved searches through the user sub-resource.";

    public override async Task RunAsync(SampleContext context)
    {
        var me = (await context.Api.GetUsersMeAsync(
            fields: "id,login",
            cancellationToken: context.CancellationToken)).Data;

        var queries = (await context.Api.GetUsersByIdSavedQueriesAsync(
            me.Id!,
            fields: "id,name",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {queries.Count} saved quer(ies) for {me.Login}");
        foreach (var query in queries.Take(5))
        {
            context.WriteLine($"  {query.Name}");
        }
    }
}