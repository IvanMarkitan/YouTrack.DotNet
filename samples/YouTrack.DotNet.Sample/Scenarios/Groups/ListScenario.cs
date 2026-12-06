using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Groups;

public sealed class ListScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the user groups with their member counts.";

    public override async Task RunAsync(SampleContext context)
    {
        var groups = (await context.Api.GetGroupsAsync(
            new GetGroupsParameters { Fields = "id,name,usersCount" },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {groups.Count} group(s)");
        foreach (var group in groups.Take(10))
        {
            context.WriteLine($"  {group.Id}  {group.Name}  ({group.UsersCount} users)");
        }
    }
}