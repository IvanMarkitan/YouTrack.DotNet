namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class ReadScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Read one issue by its readable id with a narrow selector.";

    public override async Task RunAsync(SampleContext context)
    {
        var issue = (await context.Api.GetIssuesByIdAsync(
            await context.AnyIssueIdAsync(),
            fields: "$type,id,idReadable,summary,description,created,updated,project(id,shortName),reporter(login)",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        context.WriteLine($"  project: {issue.Project?.ShortName}, reporter: {issue.Reporter?.Login}");
    }
}