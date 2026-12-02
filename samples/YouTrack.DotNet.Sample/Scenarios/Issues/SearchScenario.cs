namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class SearchScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Search a project with the search syntax and an explicit field selector.";

    public override async Task RunAsync(SampleContext context)
    {
        var issues = await context.Api.GetIssuesAsync(
            query: $"project: {context.ProjectShortName} #Unresolved",
            fields: "$type,id,idReadable,summary,project(id,shortName)",
            top: 10,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {issues.Count} matching issue(s)");
        foreach (var issue in issues)
        {
            context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        }
    }
}