namespace YouTrack.DotNet.Sample.Scenarios.AgileBoards;

public sealed class BoardsScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the agile boards the token can see.";

    public override async Task RunAsync(SampleContext context)
    {
        var boards = (await context.Api.GetAgilesAsync(
            fields: "id,name",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {boards.Count} board(s)");
        foreach (var board in boards.Take(10))
        {
            context.WriteLine($"  {board.Id}  {board.Name}");
        }
    }
}