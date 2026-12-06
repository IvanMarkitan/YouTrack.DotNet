namespace YouTrack.DotNet.Sample.Scenarios.Roles;

public sealed class PermissionsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Count the permissions granted by each role.";

    public override async Task RunAsync(SampleContext context)
    {
        var roles = (await context.Api.GetRolesAsync(
            fields: "id,name,permissions(name)",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {roles.Count} role(s)");
        foreach (var role in roles.Take(10))
        {
            context.WriteLine($"  {role.Name}: {role.Permissions?.Count ?? 0} permission(s)");
        }
    }
}