using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Tags;

public sealed class IssuesScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "List the issues that carry the first tag.";

    public override async Task RunAsync(SampleContext context)
    {
        var tags = (await context.Api.GetTagsAsync(
            new GetTagsParameters { Fields = "id,name", Top = 1 },
            cancellationToken: context.CancellationToken)).Data;

        var tag = tags.FirstOrDefault();
        if (tag is null)
        {
            context.WriteLine("  no tags to list issues for");
            return;
        }

        var issues = (await context.Api.GetTagsByIdIssuesAsync(
            tag.Id!,
            new GetTagsByIdIssuesParameters { Fields = "id,idReadable,summary", Top = 10 },
            cancellationToken: context.CancellationToken)).Data;

        context.WriteLine($"  {issues.Count} issue(s) tagged '{tag.Name}'");
        foreach (var issue in issues)
        {
            context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        }
    }
}