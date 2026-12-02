namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class RolesScenario : ISampleScenario
{
    public string Name => "roles.list";

    public string Group => "Roles";

    public string Description => "List the roles defined on the installation.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var roles = await context.Api.GetRolesAsync(
            fields: "id,name,description",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {roles.Count} role(s)");
        foreach (var role in roles.Take(10))
        {
            context.WriteLine($"  {role.Name}  {role.Description}");
        }
    }
}