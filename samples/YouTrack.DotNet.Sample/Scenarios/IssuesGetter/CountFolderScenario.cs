using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.IssuesGetter;

public sealed class CountFolderScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Count the unresolved issues of a project passed as the folder.";

    public override async Task RunAsync(SampleContext context)
    {
        var projectId = await context.ProjectIdAsync();

        var response = (await context.Api.PostIssuesGetterCountAsync(
            new IssueCountResponseRequest
            {
                Folder = new Project { Id = projectId },
                Query = "#Unresolved",
            },
            fields: "$type,count",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {response.Count} unresolved issue(s) in {context.ProjectShortName}");
    }
}