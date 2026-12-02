namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class AssignedRolesScenario : ISampleScenario
{
    public string Name => "assigned-roles.list";

    public string Group => "Assigned roles";

    public string Description => "List the roles assigned to users and groups.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var assignments = await context.Api.GetAssignedRolesAsync(
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {assignments.Count} assignment(s)");
        foreach (var assignment in assignments.Take(5))
        {
            context.WriteLine($"  {assignment.Id}");
        }
    }
}