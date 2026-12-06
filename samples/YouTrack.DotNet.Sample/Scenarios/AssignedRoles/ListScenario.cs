using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.AssignedRoles;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the roles assigned to users and groups.";

    public override async Task RunAsync(SampleContext context)
    {
        var assignments = (await context.Api.GetAssignedRolesAsync(
            new GetAssignedRolesParameters(),
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {assignments.Count} assignment(s)");
        foreach (var assignment in assignments.Take(5))
        {
            context.WriteLine($"  {assignment.Id}");
        }
    }
}