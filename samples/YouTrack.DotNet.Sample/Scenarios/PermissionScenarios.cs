namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class PermissionsScenario : ISampleScenario
{
    public string Name => "permissions.list";

    public string Group => "Permissions";

    public string Description => "List the permissions the role model knows about.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var permissions = await context.Api.GetPermissionsAsync(
            fields: "id,name",
            top: 20,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {permissions.Count} permission(s)");
        foreach (var permission in permissions.Take(10))
        {
            context.WriteLine($"  {permission.Name}");
        }
    }
}