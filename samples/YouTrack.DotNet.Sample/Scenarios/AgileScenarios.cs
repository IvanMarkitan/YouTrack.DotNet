namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class AgileBoardsScenario : ISampleScenario
{
    public string Name => "agiles.boards";

    public string Group => "Agile boards";

    public string Description => "List the agile boards the token can see.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var boards = await context.Api.GetAgilesAsync(
            fields: "id,name",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {boards.Count} board(s)");
        foreach (var board in boards.Take(10))
        {
            context.WriteLine($"  {board.Id}  {board.Name}");
        }
    }
}

public sealed class AgileSprintsScenario : ISampleScenario
{
    public string Name => "agiles.sprints";

    public string Group => "Agile boards";

    public string Description => "Read the sprints of the first agile board.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var boards = await context.Api.GetAgilesAsync(
            fields: "id,name",
            cancellationToken: context.CancellationToken);

        var board = boards.FirstOrDefault()
            ?? throw new InvalidOperationException("This installation has no agile boards.");

        var sprints = await context.Api.GetAgilesByIdSprintsAsync(
            board.Id!,
            fields: "id,name,start,finish",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  '{board.Name}' has {sprints.Count} sprint(s)");
        foreach (var sprint in sprints.Take(5))
        {
            context.WriteLine($"  {sprint.Id}  {sprint.Name}  {sprint.Start}-{sprint.Finish}");
        }
    }
}