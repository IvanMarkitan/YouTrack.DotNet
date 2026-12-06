namespace YouTrack.DotNet.Sample.Scenarios.Permissions;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the permissions the role model knows about.";

    public override async Task RunAsync(SampleContext context)
    {
        var permissions = (await context.Api.GetPermissionsAsync(
            fields: "id,name",
            top: 20,
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {permissions.Count} permission(s)");
        foreach (var permission in permissions.Take(10))
        {
            context.WriteLine($"  {permission.Name}");
        }
    }
}