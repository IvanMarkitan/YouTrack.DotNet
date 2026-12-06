namespace YouTrack.DotNet.Sample.Scenarios.AgileBoards;

public sealed class BoardScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one board with its current sprint.";

    public override async Task RunAsync(SampleContext context)
    {
        var boards = (await context.Api.GetAgilesAsync(
            fields: "id,name",
            cancellationToken: context.CancellationToken)).Data;

        var board = boards.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation has no agile boards.");

        var detail = (await context.Api.GetAgilesByIdAsync(
            board.Id!,
            fields: "id,name,currentSprint(id,name)",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {detail.Name}  current sprint: {detail.CurrentSprint?.Name ?? "none"}");
    }
}