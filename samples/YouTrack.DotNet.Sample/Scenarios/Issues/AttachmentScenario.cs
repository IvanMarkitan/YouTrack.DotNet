using System.Text;

namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class AttachmentScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Upload an in-memory file as a multipart attachment, then delete it.";

    public override bool IsMutating => true;

    public override async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync("Attachment target for the sample");

        try
        {
            await using var payload = new MemoryStream(
                Encoding.UTF8.GetBytes("Uploaded by the YouTrack.DotNet sample.\n"));

            var attachments = (await context.Api.PostIssuesByIdAttachmentsAsync(
                issue.Id!,
                payload,
                "sample.txt",
                fields: "$type,id,name,size",
                cancellationToken: context.CancellationToken)).Data;

            var attachment = attachments.FirstOrDefault()
                ?? throw new InvalidOperationException("The server returned no attachment.");

            context.WriteLine($"  uploaded {attachment.Name} ({attachment.Size} bytes)");

            await context.Api.DeleteIssuesByIdAttachmentsByIssueAttachmentIdAsync(
                issue.Id!,
                attachment.Id!,
                cancellationToken: context.CancellationToken);
            context.WriteLine("  attachment deleted");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, cancellationToken: context.CancellationToken));
        }
    }
}