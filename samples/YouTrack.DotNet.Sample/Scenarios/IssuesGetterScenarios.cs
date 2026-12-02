using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class IssueCountScenario : ISampleScenario
{
    public string Name => "issues.count";

    public string Group => "Issues getter";

    public string Description => "Count the issues matching a query without downloading them.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var response = await context.Api.PostIssuesGetterCountAsync(
            new IssueCountResponse
            {
                Query = $"project: {context.ProjectShortName} #Unresolved",
            },
            fields: "$type,count,query",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {response.Count} unresolved issue(s) for '{response.Query}'");
    }
}