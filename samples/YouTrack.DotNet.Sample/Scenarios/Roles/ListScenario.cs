namespace YouTrack.DotNet.Sample.Scenarios.Roles;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the roles defined on the installation.";

    public override async Task RunAsync(SampleContext context)
    {
        var roles = (await context.Api.GetRolesAsync(
            fields: "id,name,description",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {roles.Count} role(s)");
        foreach (var role in roles.Take(10))
        {
            context.WriteLine($"  {role.Name}  {role.Description}");
        }
    }
}