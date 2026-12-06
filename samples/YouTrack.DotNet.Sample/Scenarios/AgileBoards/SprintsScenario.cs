namespace YouTrack.DotNet.Sample.Scenarios.AgileBoards;

public sealed class SprintsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read the sprints of the first agile board.";

    public override async Task RunAsync(SampleContext context)
    {
        var boards = (await context.Api.GetAgilesAsync(
            fields: "id,name",
            cancellationToken: context.CancellationToken)).Data;

        var board = boards.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation has no agile boards.");

        var sprints = (await context.Api.GetAgilesByIdSprintsAsync(
            board.Id!,
            fields: "id,name,start,finish",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  '{board.Name}' has {sprints.Count} sprint(s)");
        foreach (var sprint in sprints.Take(5))
        {
            context.WriteLine($"  {sprint.Id}  {sprint.Name}  {sprint.Start}-{sprint.Finish}");
        }
    }
}