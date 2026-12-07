using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.IssuesGetter;

public sealed class CountQueryScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Count every issue in the scratch project, resolved or not.";

    public override async Task RunAsync(SampleContext context)
    {
        var response = (await context.Api.PostIssuesGetterCountAsync(
            new IssueCountResponseRequest
            {
                Query = $"project: {context.ProjectShortName}",
            },
            fields: "$type,count,query",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {response.Count} issue(s) in {context.ProjectShortName}");
    }
}