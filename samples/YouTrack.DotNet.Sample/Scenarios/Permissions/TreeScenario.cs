namespace YouTrack.DotNet.Sample.Scenarios.Permissions;

public sealed class TreeScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read each permission with the permissions it implies and depends on.";

    public override async Task RunAsync(SampleContext context)
    {
        var permissions = (await context.Api.GetPermissionsAsync(
            fields: "id,name,impliedPermissions(name),dependentPermissions(name)",
            top: 10,
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {permissions.Count} permission(s) with their relationships");
        foreach (var permission in permissions.Take(5))
        {
            context.WriteLine(
                $"  {permission.Name}: implies {permission.ImpliedPermissions?.Count ?? 0}, requires {permission.DependentPermissions?.Count ?? 0}");
        }
    }
}