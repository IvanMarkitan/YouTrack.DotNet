using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Groups;

public sealed class OwnUsersScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read the users who belong to the first group directly.";

    public override async Task RunAsync(SampleContext context)
    {
        var groups = await context.Api.GetGroupsAsync(
            new GetGroupsParameters { Fields = "id,name", Top = 1 },
            cancellationToken: context.CancellationToken);

        var group = groups.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation has no user groups.");

        var users = await context.Api.GetGroupsByIdOwnUsersAsync(
            group.Id!,
            fields: "id,login,fullName",
            top: 10,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  '{group.Name}' has {users.Count} own user(s)");
        foreach (var user in users)
        {
            context.WriteLine($"  {user.Login}  {user.FullName}");
        }
    }
}