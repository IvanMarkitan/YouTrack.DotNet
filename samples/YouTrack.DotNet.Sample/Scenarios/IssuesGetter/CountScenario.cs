using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.IssuesGetter;

public sealed class CountScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Count the issues matching a query without downloading them.";

    public override async Task RunAsync(SampleContext context)
    {
        var response = (await context.Api.PostIssuesGetterCountAsync(
            new IssueCountResponseRequest
            {
                Query = $"project: {context.ProjectShortName} #Unresolved",
            },
            fields: "$type,count,query",
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {response.Count} unresolved issue(s) for '{response.Query}'");
    }
}