namespace YouTrack.DotNet.Sample.Scenarios.Roles;

public sealed class SingleScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one role by its id.";

    public override async Task RunAsync(SampleContext context)
    {
        var roles = (await context.Api.GetRolesAsync(
            fields: "id",
            top: 1,
            cancellationToken: context.CancellationToken)).Data;

        var first = roles.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation defines no roles.");

        var role = (await context.Api.GetRolesByIdAsync(
            first.Id!,
            fields: "id,name,description",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {role.Name}  {role.Description}");
    }
}