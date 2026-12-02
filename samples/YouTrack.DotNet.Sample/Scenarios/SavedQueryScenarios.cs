using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class ListSavedQueriesScenario : ISampleScenario
{
    public string Name => "saved-queries.list";

    public string Group => "Saved queries";

    public string Description => "List the saved searches of the current user.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var queries = await context.Api.GetSavedQueriesAsync(
            fields: "id,name,query",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {queries.Count} saved quer(ies)");
        foreach (var query in queries.Take(10))
        {
            context.WriteLine($"  {query.Name}: {query.Query}");
        }
    }
}

public sealed class CreateSavedQueryScenario : ISampleScenario
{
    public string Name => "saved-queries.create";

    public string Group => "Saved queries";

    public string Description => "Create a saved search and delete it again.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var name = $"Sample saved query {DateTimeOffset.UtcNow:yyyyMMddHHmmss}";

        var query = await context.Api.PostSavedQueriesAsync(
            new SavedQuery
            {
                Name = name,
                Query = $"project: {context.ProjectShortName} #Unresolved",
            },
            fields: "$type,id,name,query",
            cancellationToken: context.CancellationToken);

        try
        {
            context.WriteLine($"  created '{query.Name}' ({query.Id})");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteSavedQueriesByIdAsync(query.Id!, context.CancellationToken));
            context.WriteLine("  saved query deleted");
        }
    }
}