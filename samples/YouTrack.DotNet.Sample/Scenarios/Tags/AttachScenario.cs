using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Tags;

public sealed class AttachScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Create a tag, attach it to a probe issue, detach and delete it.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var name = $"sample-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";

        var tag = (await context.Api.PostTagsAsync(
            new TagRequest { Name = name },
            fields: "$type,id,name",
            cancellationToken: context.CancellationToken)).Data;

        var issue = await context.CreateProbeIssueAsync("Tag target for the sample");

        try
        {
            await context.Api.PostIssuesByIdTagsAsync(
                issue.Id!,
                new TagRequest { Id = tag.Id },
                fields: "$type,id,name",
                cancellationToken: context.CancellationToken);

            var attached = (await context.Api.GetIssuesByIdTagsAsync(
                issue.Id!,
                fields: "id,name",
                cancellationToken: context.CancellationToken)).Data;

            context.WriteLine($"  {attached.Count} tag(s) on {issue.IdReadable}");

            await context.Api.DeleteIssuesByIdTagsByTagIdAsync(
                issue.Id!,
                tag.Id!,
                cancellationToken: context.CancellationToken);
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, cancellationToken: context.CancellationToken));
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteTagsByIdAsync(tag.Id!, cancellationToken: context.CancellationToken));
            context.WriteLine("  tag and probe issue deleted");
        }
    }
}