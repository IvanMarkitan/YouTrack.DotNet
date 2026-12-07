using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.SavedQueries;

public sealed class CreateScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Create a saved search and delete it again.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var name = $"Sample saved query {DateTimeOffset.UtcNow:yyyyMMddHHmmss}";

        var query = (await context.Api.PostSavedQueriesAsync(
            new SavedQueryRequest
            {
                Name = name,
                Query = $"project: {context.ProjectShortName} #Unresolved",
            },
            fields: "$type,id,name,query",
            cancellationToken: context.CancellationToken)).Data;

        try
        {
            context.WriteLine($"  created '{query.Name}' ({query.Id})");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteSavedQueriesByIdAsync(query.Id!, cancellationToken: context.CancellationToken));
            context.WriteLine("  saved query deleted");
        }
    }
}