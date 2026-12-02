namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class ListGroupsScenario : ISampleScenario
{
    public string Name => "groups.list";

    public string Group => "User groups";

    public string Description => "List the user groups with their member counts.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var groups = await context.Api.GetGroupsAsync(
            fields: "id,name,usersCount",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {groups.Count} group(s)");
        foreach (var group in groups.Take(10))
        {
            context.WriteLine($"  {group.Id}  {group.Name}  ({group.UsersCount} users)");
        }
    }
}

public sealed class GroupMembersScenario : ISampleScenario
{
    public string Name => "groups.members";

    public string Group => "User groups";

    public string Description => "Read the direct members of the first group.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var groups = await context.Api.GetGroupsAsync(
            fields: "id,name",
            top: 1,
            cancellationToken: context.CancellationToken);

        var group = groups.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation has no user groups.");

        var users = await context.Api.GetGroupsByIdUsersAsync(
            group.Id!,
            fields: "id,login,fullName",
            top: 10,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  '{group.Name}' has {users.Count} direct member(s)");
        foreach (var user in users)
        {
            context.WriteLine($"  {user.Login}  {user.FullName}");
        }
    }
}