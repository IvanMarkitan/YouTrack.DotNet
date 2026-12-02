namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class MeScenario : ISampleScenario
{
    public string Name => "users.me";

    public string Group => "Users";

    public string Description => "Read the account that owns the token.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var me = await context.Api.GetUsersMeAsync(
            fields: "id,login,fullName,email",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {me.Login} ({me.FullName}, {me.Email})");
    }
}

public sealed class ListUsersScenario : ISampleScenario
{
    public string Name => "users.list";

    public string Group => "Users";

    public string Description => "Page through the user directory.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var users = await context.Api.GetUsersAsync(
            fields: "id,login,fullName,banned",
            top: 20,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {users.Count} user(s)");
        foreach (var user in users.Take(10))
        {
            context.WriteLine($"  {user.Login}  {user.FullName}");
        }
    }
}

public sealed class UserSavedQueriesScenario : ISampleScenario
{
    public string Name => "users.saved-queries";

    public string Group => "Users";

    public string Description => "Read another user's saved searches through the user sub-resource.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var me = await context.Api.GetUsersMeAsync(
            fields: "id,login",
            cancellationToken: context.CancellationToken);

        var queries = await context.Api.GetUsersByIdSavedQueriesAsync(
            me.Id!,
            fields: "id,name",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {queries.Count} saved quer(ies) for {me.Login}");
        foreach (var query in queries.Take(5))
        {
            context.WriteLine($"  {query.Name}");
        }
    }
}