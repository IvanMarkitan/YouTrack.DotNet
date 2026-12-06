using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.AssignedRoles;

public sealed class SingleScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one role assignment by its id.";

    public override async Task RunAsync(SampleContext context)
    {
        var assignments = (await context.Api.GetAssignedRolesAsync(
            new GetAssignedRolesParameters { Fields = "id", Top = 1 },
            cancellationToken: context.CancellationToken)).Data;

        var first = assignments.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation has no role assignments.");

        var assignment = (await context.Api.GetAssignedRolesByIdAsync(
            first.Id!,
            fields: "id,role(name,description)",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {assignment.Id}  {assignment.Role?.Name}  {assignment.Role?.Description}");
    }
}