# Samples

`YouTrack.DotNet.Sample` is a console app that runs **37 use cases across the 18 resource
groups** of the API. Each scenario is a complete interaction — not a signature stub — and prints
what it asked for and what came back.

The sample references the published `YouTrack.DotNet` package, not `src/`, so it exercises exactly
what a consumer installs.

## Run it

Set a token for a scratch project, then pick the scenarios you want:

```cmd
set "YOUTRACK_TOKEN=perm:your-token"
set "YOUTRACK_URL=https://youtrack.example.com"
set "YOUTRACK_PROJECT=DEMO"

dotnet run --project samples/YouTrack.DotNet.Sample -- --list
dotnet run --project samples/YouTrack.DotNet.Sample -- --scenario issues.search
dotnet run --project samples/YouTrack.DotNet.Sample -- --group Issues
dotnet run --project samples/YouTrack.DotNet.Sample -- --all
```

| Variable | Meaning |
| --- | --- |
| `YOUTRACK_TOKEN` | Permanent token. Required to run anything. |
| `YOUTRACK_URL` | Server root (`https://host`) or API root (`https://host/api`). Defaults to `YouTrackClient.DefaultBaseUrl`. |
| `YOUTRACK_PROJECT` | Short name of the scratch project. Defaults to `DEMO`. |
| `YOUTRACK_COMMAND` | Command text used by `issues.command`. Defaults to `State Fixed`. |

`--read-only` runs only the scenarios that never create, change or delete data. Every scenario that
writes creates a **probe issue** (or probe tag or saved query), uses it, and deletes it again in a
`finally` block. Point `YOUTRACK_PROJECT` at a project you can afford to leave a deleted issue in,
and keep the token out of shell history.

## What runs

| Group | Scenario | Mode | Calls |
| --- | --- | --- | --- |
| Issues | `issues.search` | read | `GetIssuesAsync` |
| Issues | `issues.read` | read | `GetIssuesByIdAsync` |
| Issues | `issues.page` | read | `GetIssuesAsync` with `skip`/`top` |
| Issues | `issues.create` | write | `PostIssuesAsync`, `GetIssuesByIdAsync`, `DeleteIssuesByIdAsync` |
| Issues | `issues.comment` | write | `PostIssuesByIdCommentsAsync`, `DeleteIssuesByIdCommentsByIssueCommentIdAsync` |
| Issues | `issues.attachment` | write | `PostIssuesByIdAttachmentsAsync`, `DeleteIssuesByIdAttachmentsByIssueAttachmentIdAsync` |
| Issues | `issues.command` | write | `PostCommandsAsync` |
| Issues | `issues.link` | write | `GetIssueLinkTypesAsync`, `PostIssuesByIdLinksByIssueLinkIdIssuesAsync`, `GetIssuesByIdLinksAsync` |
| Issues | `issues.custom-fields` | read | `GetIssuesByIdCustomFieldsAsync` |
| Issues | `issues.work-item` | write | `PostIssuesByIdTimeTrackingWorkItemsAsync`, `DeleteIssuesByIdTimeTrackingWorkItemsByIssueWorkItemIdAsync` |
| Activities | `activities.recent` | read | `GetActivitiesAsync` |
| Activities page | `activities.page` | read | `GetActivitiesPageAsync` |
| Admin | `admin.projects` | read | `GetAdminProjectsAsync` |
| Admin | `admin.custom-fields` | read | `GetAdminCustomFieldSettingsCustomFieldsAsync` |
| Admin | `admin.telemetry` | read | `GetAdminTelemetryAsync` |
| Agile boards | `agiles.boards` | read | `GetAgilesAsync` |
| Agile boards | `agiles.sprints` | read | `GetAgilesByIdSprintsAsync` |
| Knowledge base articles | `articles.list` | read | `GetArticlesAsync` |
| Knowledge base articles | `articles.read` | read | `GetArticlesByIdAsync` |
| Knowledge base articles | `articles.comments` | read | `GetArticlesByIdCommentsAsync` |
| Assigned roles | `assigned-roles.list` | read | `GetAssignedRolesAsync` |
| Commands | `commands.assist` | read | `PostCommandsAssistAsync` |
| User groups | `groups.list` | read | `GetGroupsAsync` |
| User groups | `groups.members` | read | `GetGroupsByIdUsersAsync` |
| Issue link types | `issue-link-types.list` | read | `GetIssueLinkTypesAsync` |
| Issues getter | `issues.count` | read | `PostIssuesGetterCountAsync` |
| Permissions | `permissions.list` | read | `GetPermissionsAsync` |
| Roles | `roles.list` | read | `GetRolesAsync` |
| Saved queries | `saved-queries.list` | read | `GetSavedQueriesAsync` |
| Saved queries | `saved-queries.create` | write | `PostSavedQueriesAsync`, `DeleteSavedQueriesByIdAsync` |
| Search | `search.assist` | read | `PostSearchAssistAsync` |
| Tags | `tags.list` | read | `GetTagsAsync` |
| Tags | `tags.attach` | write | `PostTagsAsync`, `PostIssuesByIdTagsAsync`, `GetIssuesByIdTagsAsync`, `DeleteIssuesByIdTagsByTagIdAsync`, `DeleteTagsByIdAsync` |
| Users | `users.me` | read | `GetUsersMeAsync` |
| Users | `users.list` | read | `GetUsersAsync` |
| Users | `users.saved-queries` | read | `GetUsersByIdSavedQueriesAsync` |
| Work items | `work-items.report` | read | `GetWorkItemsAsync` |

Two scenarios depend on the installation, not the client: `articles.*` needs the knowledge base,
and `issues.work-item` needs time tracking enabled in the project. A missing feature fails that
scenario with the server's own message and leaves the rest of the run untouched. The activity
endpoints also reject a request without a `categories` filter, so the two activity scenarios pass
`IssueCreatedCategory,CommentsCategory`.

## How a scenario is written

Every scenario is one class implementing `ISampleScenario`. It gets the `IYouTrackApi` instance, a
`TextWriter`, and a `SampleContext` that resolves the scratch project and its first issue once and
caches them:

```csharp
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

        foreach (var issue in issues)
        {
            context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        }
    }
}
```

A writing scenario wraps the probe in `try`/`finally`, so an exception still removes what it
created:

```csharp
var issue = await context.CreateProbeIssueAsync("Comment target for the sample");

try
{
    var comment = await context.Api.PostIssuesByIdCommentsAsync(
        issue.Id!,
        new IssueComment { Text = "Posted by the YouTrack.DotNet sample." },
        fields: "$type,id,text",
        cancellationToken: context.CancellationToken);
}
finally
{
    await context.DeleteIfPresentAsync(
        () => context.Api.DeleteIssuesByIdAsync(issue.Id!, context.CancellationToken));
}
```

The URL handling, serialization and error translation are the client's; the scenario only chooses
what to call. For task-level recipes that go deeper than one call, see the [Cookbook](Cookbook.md);
for every signature, the [API reference](API-Reference.md).

## Verified offline

The scenarios are not just documentation that compiles. `tests/YouTrack.DotNet.Sample.Tests`
runs each one through `YouTrackClient` against a stubbed `HttpMessageHandler` with canned JSON, so
the real URI building, request bodies and deserialization execute in CI with no server:

```cmd
dotnet test YouTrack.DotNet.slnx
```

The theory enumerates `ScenarioCatalog.All`, so a new scenario that is missing a fixture fails with
a 404 instead of silently passing. The runtime variables above are not needed for that run.

## Where the code lives

| Path | Contents |
| --- | --- |
| `samples/YouTrack.DotNet.Sample/Program.cs` | Argument parsing, dependency injection, the scenario runner |
| `samples/YouTrack.DotNet.Sample/SampleContext.cs` | Scratch project and probe helpers |
| `samples/YouTrack.DotNet.Sample/Scenarios/` | One file per resource group, 37 scenarios |
| `samples/YouTrack.DotNet.Sample/ScenarioCatalog.cs` | The ordered list `--list` prints |
| `tests/YouTrack.DotNet.Sample.Tests/` | The stub, the fixtures and the offline theory |

This page itself lives in `docs/samples/`, outside `docs/wiki/`, so it is published to this site
only and never to the GitHub wiki.