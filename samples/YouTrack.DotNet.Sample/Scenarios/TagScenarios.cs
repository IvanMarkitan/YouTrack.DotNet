using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class ListTagsScenario : ISampleScenario
{
    public string Name => "tags.list";

    public string Group => "Tags";

    public string Description => "List the tags visible to the token.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var tags = await context.Api.GetTagsAsync(
            fields: "id,name",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {tags.Count} tag(s)");
        foreach (var tag in tags.Take(10))
        {
            context.WriteLine($"  {tag.Id}  {tag.Name}");
        }
    }
}

public sealed class AttachTagScenario : ISampleScenario
{
    public string Name => "tags.attach";

    public string Group => "Tags";

    public string Description => "Create a tag, attach it to a probe issue, detach and delete it.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var name = $"sample-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";

        var tag = await context.Api.PostTagsAsync(
            new Tag { Name = name },
            fields: "$type,id,name",
            cancellationToken: context.CancellationToken);

        var issue = await context.CreateProbeIssueAsync("Tag target for the sample");

        try
        {
            await context.Api.PostIssuesByIdTagsAsync(
                issue.Id!,
                new Tag { Id = tag.Id },
                fields: "$type,id,name",
                cancellationToken: context.CancellationToken);

            var attached = await context.Api.GetIssuesByIdTagsAsync(
                issue.Id!,
                fields: "id,name",
                cancellationToken: context.CancellationToken);

            context.WriteLine($"  {attached.Count} tag(s) on {issue.IdReadable}");

            await context.Api.DeleteIssuesByIdTagsByTagIdAsync(
                issue.Id!,
                tag.Id!,
                context.CancellationToken);
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, context.CancellationToken));
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteTagsByIdAsync(tag.Id!, context.CancellationToken));
            context.WriteLine("  tag and probe issue deleted");
        }
    }
}