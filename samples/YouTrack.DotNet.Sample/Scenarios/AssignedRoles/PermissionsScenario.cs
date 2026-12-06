using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.AssignedRoles;

public sealed class PermissionsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Count the permissions behind each assigned role.";

    public override async Task RunAsync(SampleContext context)
    {
        var assignments = (await context.Api.GetAssignedRolesAsync(
            new GetAssignedRolesParameters { Fields = "id,role(name,permissions(name))" },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {assignments.Count} assignment(s)");
        foreach (var assignment in assignments.Take(5))
        {
            context.WriteLine(
                $"  {assignment.Role?.Name}: {assignment.Role?.Permissions?.Count ?? 0} permission(s)");
        }
    }
}