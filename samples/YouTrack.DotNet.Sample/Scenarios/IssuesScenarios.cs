using System.Text;
using YouTrack.DotNet.Contracts;

namespace YouTrack.DotNet.Sample.Scenarios;

public sealed class SearchIssuesScenario : ISampleScenario
{
    public string Name => "issues.search";

    public string Group => "Issues";

    public string Description => "Search a project with the search syntax and an explicit field selector.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var issues = await context.Api.GetIssuesAsync(
            query: $"project: {context.ProjectShortName} #Unresolved",
            fields: "$type,id,idReadable,summary,project(id,shortName)",
            top: 10,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {issues.Count} matching issue(s)");
        foreach (var issue in issues)
        {
            context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        }
    }
}

public sealed class ReadIssueScenario : ISampleScenario
{
    public string Name => "issues.read";

    public string Group => "Issues";

    public string Description => "Read one issue by its readable id with a narrow selector.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var issue = await context.Api.GetIssuesByIdAsync(
            await context.AnyIssueIdAsync(),
            fields: "$type,id,idReadable,summary,description,created,updated,project(id,shortName),reporter(login)",
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        context.WriteLine($"  project: {issue.Project?.ShortName}, reporter: {issue.Reporter?.Login}");
    }
}

public sealed class PageIssuesScenario : ISampleScenario
{
    public string Name => "issues.page";

    public string Group => "Issues";

    public string Description => "Walk a result set with $skip and $top until a short page arrives.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        const int pageSize = 20;
        var seen = 0;

        for (var skip = 0; ; skip += pageSize)
        {
            var page = await context.Api.GetIssuesAsync(
                query: $"project: {context.ProjectShortName}",
                fields: "id,idReadable",
                skip: skip,
                top: pageSize,
                cancellationToken: context.CancellationToken);

            seen += page.Count;
            context.WriteLine($"  page at skip={skip}: {page.Count} issue(s)");

            if (page.Count < pageSize)
            {
                break;
            }
        }

        context.WriteLine($"  {seen} issue(s) in total");
    }
}

public sealed class CreateIssueScenario : ISampleScenario
{
    public string Name => "issues.create";

    public string Group => "Issues";

    public string Description => "Create an issue and delete the probe again.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync(
            $"Created by the YouTrack.DotNet sample at {DateTimeOffset.UtcNow:u}");

        try
        {
            context.WriteLine($"  created {issue.IdReadable} ({issue.Id})");

            var reread = await context.Api.GetIssuesByIdAsync(
                issue.Id!,
                fields: "$type,id,idReadable,summary",
                cancellationToken: context.CancellationToken);

            context.WriteLine($"  read back: {reread.Summary}");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, context.CancellationToken));
            context.WriteLine("  probe issue deleted");
        }
    }
}

public sealed class CommentOnIssueScenario : ISampleScenario
{
    public string Name => "issues.comment";

    public string Group => "Issues";

    public string Description => "Add a comment to a probe issue and remove it again.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync("Comment target for the sample");

        try
        {
            var comment = await context.Api.PostIssuesByIdCommentsAsync(
                issue.Id!,
                new IssueComment { Text = "Posted by the YouTrack.DotNet sample." },
                fields: "$type,id,text,created,author(login)",
                cancellationToken: context.CancellationToken);

            context.WriteLine($"  comment {comment.Id}: {comment.Text}");

            await context.Api.DeleteIssuesByIdCommentsByIssueCommentIdAsync(
                issue.Id!,
                comment.Id!,
                context.CancellationToken);
            context.WriteLine("  comment deleted");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, context.CancellationToken));
        }
    }
}

public sealed class UploadAttachmentScenario : ISampleScenario
{
    public string Name => "issues.attachment";

    public string Group => "Issues";

    public string Description => "Upload an in-memory file as a multipart attachment, then delete it.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync("Attachment target for the sample");

        try
        {
            await using var payload = new MemoryStream(
                Encoding.UTF8.GetBytes("Uploaded by the YouTrack.DotNet sample.\n"));

            var attachments = await context.Api.PostIssuesByIdAttachmentsAsync(
                issue.Id!,
                payload,
                "sample.txt",
                fields: "$type,id,name,size",
                cancellationToken: context.CancellationToken);

            var attachment = attachments.FirstOrDefault()
                ?? throw new InvalidOperationException("The server returned no attachment.");

            context.WriteLine($"  uploaded {attachment.Name} ({attachment.Size} bytes)");

            await context.Api.DeleteIssuesByIdAttachmentsByIssueAttachmentIdAsync(
                issue.Id!,
                attachment.Id!,
                context.CancellationToken);
            context.WriteLine("  attachment deleted");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, context.CancellationToken));
        }
    }
}

public sealed class RunCommandScenario : ISampleScenario
{
    public string Name => "issues.command";

    public string Group => "Issues";

    public string Description => "Apply a YouTrack command to a probe issue; illegal transitions are data, not HTTP errors.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var query = Environment.GetEnvironmentVariable("YOUTRACK_COMMAND")?.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            query = "State Fixed";
        }

        var issue = await context.CreateProbeIssueAsync("Command target for the sample");

        try
        {
            var result = await context.Api.PostCommandsAsync(
                new CommandList
                {
                    Query = query,
                    Issues = [new Issue { Id = issue.Id }],
                    Silent = true,
                },
                fields: "$type,commands(description,error),issues(id,idReadable)",
                cancellationToken: context.CancellationToken);

            foreach (var command in result.Commands ?? [])
            {
                context.WriteLine($"  {command.Description}{(command.Error == true ? " (error)" : string.Empty)}");
            }

            context.WriteLine($"  ran '{query}' on {issue.IdReadable}");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, context.CancellationToken));
        }
    }
}

public sealed class LinkIssuesScenario : ISampleScenario
{
    public string Name => "issues.link";

    public string Group => "Issues";

    public string Description => "Link two probe issues with the first issue link type the server defines.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var source = await context.CreateProbeIssueAsync("Link source for the sample");

        try
        {
            var target = await context.CreateProbeIssueAsync("Link target for the sample");

            try
            {
                var types = await context.Api.GetIssueLinkTypesAsync(
                    fields: "id,name",
                    cancellationToken: context.CancellationToken);

                var type = types.FirstOrDefault(candidate => candidate.Id is not null)
                    ?? throw new InvalidOperationException("This installation defines no issue link types.");

                await context.Api.PostIssuesByIdLinksByIssueLinkIdIssuesAsync(
                    source.Id!,
                    type.Id!,
                    new Issue { Id = target.Id },
                    fields: "$type,id,idReadable",
                    cancellationToken: context.CancellationToken);

                var links = await context.Api.GetIssuesByIdLinksAsync(
                    source.Id!,
                    fields: "id,direction",
                    cancellationToken: context.CancellationToken);

                context.WriteLine(
                    $"  linked {source.IdReadable} to {target.IdReadable} with '{type.Name}'; {links.Count} link(s) on the source");
            }
            finally
            {
                await context.DeleteIfPresentAsync(
                    () => context.Api.DeleteIssuesByIdAsync(target.Id!, context.CancellationToken));
            }
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(source.Id!, context.CancellationToken));
        }
    }
}

public sealed class ReadCustomFieldsScenario : ISampleScenario
{
    public string Name => "issues.custom-fields";

    public string Group => "Issues";

    public string Description => "List the custom fields of one issue without re-reading the issue.";

    public bool IsMutating => false;

    public async Task RunAsync(SampleContext context)
    {
        var issueId = await context.AnyIssueIdAsync();

        var fields = await context.Api.GetIssuesByIdCustomFieldsAsync(
            issueId,
            cancellationToken: context.CancellationToken);

        context.WriteLine($"  {fields.Count} custom field(s) on issue {issueId}");
        foreach (var field in fields.Take(5))
        {
            context.WriteLine($"  {field.Id}");
        }
    }
}

public sealed class LogWorkScenario : ISampleScenario
{
    public string Name => "issues.work-item";

    public string Group => "Issues";

    public string Description => "Log work on a probe issue through its time-tracking sub-resource.";

    public bool IsMutating => true;

    public async Task RunAsync(SampleContext context)
    {
        var issue = await context.CreateProbeIssueAsync("Work item target for the sample");

        try
        {
            var workItem = await context.Api.PostIssuesByIdTimeTrackingWorkItemsAsync(
                issue.Id!,
                new IssueWorkItem
                {
                    Text = "Investigated by the YouTrack.DotNet sample.",
                    Duration = new DurationValue { Minutes = 30 },
                    Date = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                },
                fields: "$type,id,text,date,duration(minutes,presentation)",
                cancellationToken: context.CancellationToken);

            context.WriteLine($"  logged {workItem.Duration?.Minutes} minute(s) on {issue.IdReadable}");

            await context.Api.DeleteIssuesByIdTimeTrackingWorkItemsByIssueWorkItemIdAsync(
                issue.Id!,
                workItem.Id!,
                context.CancellationToken);
            context.WriteLine("  work item deleted");
        }
        finally
        {
            await context.DeleteIfPresentAsync(
                () => context.Api.DeleteIssuesByIdAsync(issue.Id!, context.CancellationToken));
        }
    }
}