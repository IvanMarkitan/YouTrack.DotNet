using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class CommentScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Add a comment to a probe issue and remove it again.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync("Comment target for the sample");

        try
        {
            var comment = (await context.Api.PostIssuesByIdCommentsAsync(
                issue.Id!,
                new IssueCommentRequest { Text = "Posted by the YouTrack.DotNet sample." },
                fields: "$type,id,text,created,author(login)",
                cancellationToken: context.CancellationToken)).Data;

            context.WriteLine($"  comment {comment.Id}: {comment.Text}");

            await context.Api.DeleteIssuesByIdCommentsByIssueCommentIdAsync(
                issue.Id!,
                comment.Id!,
                cancellationToken: context.CancellationToken);
            context.WriteLine("  comment deleted");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, cancellationToken: context.CancellationToken));
        }
    }
}