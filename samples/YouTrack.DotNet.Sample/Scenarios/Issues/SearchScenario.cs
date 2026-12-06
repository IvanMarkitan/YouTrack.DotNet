using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class SearchScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Search a project with the search syntax and an explicit field selector.";

    public override async Task RunAsync(SampleContext context)
    {
        var issues = (await context.Api.GetIssuesAsync(
            new GetIssuesParameters
            {
                Query = $"project: {context.ProjectShortName} #Unresolved",
                Fields = "$type,id,idReadable,summary,project(id,shortName)",
                Top = 10,
            },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {issues.Count} matching issue(s)");
        foreach (var issue in issues)
        {
            context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        }
    }
}