namespace YouTrack.DotNet.Sample.Scenarios.Users;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Page through the user directory.";

    public override async Task RunAsync(SampleContext context)
    {
        var users = (await context.Api.GetUsersAsync(
            fields: "id,login,fullName,banned",
            top: 20,
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {users.Count} user(s)");
        foreach (var user in users.Take(10))
        {
            context.WriteLine($"  {user.Login}  {user.FullName}");
        }
    }
}