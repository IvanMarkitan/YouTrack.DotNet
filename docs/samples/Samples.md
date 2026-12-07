# Samples

`YouTrack.DotNet.Sample` is a console app that runs **61 use cases across the 18 resource
groups** of the API. Each scenario is a complete interaction — not a signature stub — and prints
what it asked for and what came back.

The project compiles against the `YouTrack.DotNet` project under `src/` rather than a published
package, so a local client change is exercised without a release. Pass `-p:UsePackageReference=true`
to `dotnet build` or `dotnet test` to consume the published `YouTrack.DotNet` 0.1.6 from NuGet
instead; that version predates the `ApiResponse` envelope the scenarios call, so the package path
compiles again once a newer version is published.

```cmd
dotnet build samples/YouTrack.DotNet.Sample -p:UsePackageReference=true
```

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
| `YOUTRACK_PROJECT` | Short name of the scratch project. Defaults to `DEMO`; `--project` wins over it. |
| `YOUTRACK_COMMAND` | Command text used by `issues.command`. Defaults to `State Fixed`. |

`--project <name>` sets the scratch project for one run without touching the environment.

`--read-only` runs only the scenarios that never create, change or delete data. Every scenario that
writes creates a **probe issue** (or probe tag, saved query or link type), uses it, and deletes it
again in a `finally` block. Point `--project` or `YOUTRACK_PROJECT` at a project you can afford to
leave a deleted issue in, and keep the token out of shell history.

## Run it from code

The command line is one way in. `Program.Main` hands its arguments to `SampleApplication` when there
are any, and otherwise runs the selection written in `Program.cs`:

```csharp
var application = new SampleApplication(Console.Out, Console.Error);

await application.RunAsync(SampleOptions.For("issues.search"));
```

`SampleOptions.For` takes one selector, `ForGroup` a resource group and `Every` the whole catalog, and
each accepts `readOnly: true`. `WithProject` names the scratch project for a selection written in
code, the way `--project` does on the command line:

```csharp
await application.RunAsync(SampleOptions.ForGroup("Issues", readOnly: true).WithProject("DEMO"));
```

Pass a `SampleSettings` as the second argument when the run should not read the environment; it takes
the API root, so a server root goes through `NormalizeApiRoot` first:

```csharp
await application.RunAsync(
    SampleOptions.ForGroup("Users", readOnly: true),
    new SampleSettings(SampleSettings.NormalizeApiRoot("https://youtrack.example.com"), token, "DEMO"));
```

This path has no `--` and no arguments, so `dotnet run --project samples/YouTrack.DotNet.Sample` with
nothing after it is enough, and editing the selection in `Program.cs` is how you switch scenarios
while working in the IDE.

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
| Activities | `activities.single` | read | `GetActivitiesByIdAsync` |
| Activities | `activities.filtered` | read | `GetActivitiesAsync` with `issueQuery` |
| Activities page | `activities.page` | read | `GetActivitiesPageAsync` |
| Activities page | `activities.cursor` | read | `GetActivitiesPageAsync` with `cursor` |
| Activities page | `activities.reverse` | read | `GetActivitiesPageAsync` with `reverse` |
| Admin | `admin.projects` | read | `GetAdminProjectsAsync` |
| Admin | `admin.custom-fields` | read | `GetAdminCustomFieldSettingsCustomFieldsAsync` |
| Admin | `admin.telemetry` | read | `GetAdminTelemetryAsync` |
| Agile boards | `agiles.boards` | read | `GetAgilesAsync` |
| Agile boards | `agiles.board` | read | `GetAgilesByIdAsync` |
| Agile boards | `agiles.sprints` | read | `GetAgilesByIdSprintsAsync` |
| Knowledge base articles | `articles.list` | read | `GetArticlesAsync` |
| Knowledge base articles | `articles.read` | read | `GetArticlesByIdAsync` |
| Knowledge base articles | `articles.comments` | read | `GetArticlesByIdCommentsAsync` |
| Assigned roles | `assigned-roles.list` | read | `GetAssignedRolesAsync` |
| Assigned roles | `assigned-roles.single` | read | `GetAssignedRolesByIdAsync` |
| Assigned roles | `assigned-roles.permissions` | read | `GetAssignedRolesAsync` with role permissions |
| Commands | `commands.assist` | read | `PostCommandsAssistAsync` |
| Commands | `commands.parse-assignee` | read | `PostCommandsAssistAsync` with `assignee me` |
| Commands | `commands.parse-state` | read | `PostCommandsAssistAsync` with `State ` |
| User groups | `groups.list` | read | `GetGroupsAsync` |
| User groups | `groups.members` | read | `GetGroupsByIdUsersAsync` |
| User groups | `groups.own-users` | read | `GetGroupsByIdOwnUsersAsync` |
| Issue link types | `issue-link-types.list` | read | `GetIssueLinkTypesAsync` |
| Issue link types | `issue-link-types.single` | read | `GetIssueLinkTypesByIdAsync` |
| Issue link types | `issue-link-types.create` | write | `PostIssueLinkTypesAsync`, `DeleteIssueLinkTypesByIdAsync` |
| Issues getter | `issues.count` | read | `PostIssuesGetterCountAsync` |
| Issues getter | `issues.count-folder` | read | `PostIssuesGetterCountAsync` with a project folder |
| Issues getter | `issues.count-query` | read | `PostIssuesGetterCountAsync` with a project query |
| Permissions | `permissions.list` | read | `GetPermissionsAsync` |
| Permissions | `permissions.tree` | read | `GetPermissionsAsync` with implied and dependent permissions |
| Permissions | `permissions.paged` | read | `GetPermissionsAsync` with `skip`/`top` |
| Roles | `roles.list` | read | `GetRolesAsync` |
| Roles | `roles.single` | read | `GetRolesByIdAsync` |
| Roles | `roles.permissions` | read | `GetRolesAsync` with permissions |
| Saved queries | `saved-queries.list` | read | `GetSavedQueriesAsync` |
| Saved queries | `saved-queries.single` | read | `GetSavedQueriesByIdAsync` |
| Saved queries | `saved-queries.create` | write | `PostSavedQueriesAsync`, `DeleteSavedQueriesByIdAsync` |
| Search | `search.assist` | read | `PostSearchAssistAsync` |
| Search | `search.assist-command` | read | `PostSearchAssistAsync` with `State ` |
| Search | `search.assist-project` | read | `PostSearchAssistAsync` with `project: DEMO` |
| Tags | `tags.list` | read | `GetTagsAsync` |
| Tags | `tags.attach` | write | `PostTagsAsync`, `PostIssuesByIdTagsAsync`, `GetIssuesByIdTagsAsync`, `DeleteIssuesByIdTagsByTagIdAsync`, `DeleteTagsByIdAsync` |
| Tags | `tags.issues` | read | `GetTagsByIdIssuesAsync` |
| Users | `users.me` | read | `GetUsersMeAsync` |
| Users | `users.list` | read | `GetUsersAsync` |
| Users | `users.saved-queries` | read | `GetUsersByIdSavedQueriesAsync` |
| Work items | `work-items.report` | read | `GetWorkItemsAsync` |
| Work items | `work-items.single` | read | `GetWorkItemsByIdAsync` |
| Work items | `work-items.by-author` | read | `GetWorkItemsAsync` with `author` |

Two scenarios depend on the installation, not the client: `articles.*` needs the knowledge base,
and `issues.work-item` needs time tracking enabled in the project. A missing feature fails that
scenario with the server's own message and leaves the rest of the run untouched. The activity
endpoints also reject a request without a `categories` filter, so every `activities.*` scenario
passes one: `IssueCreatedCategory,CommentsCategory`, and `IssueCreatedCategory` alone in
`activities.filtered`.

## How a scenario is written

The scenarios are folder-based: one folder per resource group, one file per scenario. A folder's
`ScenarioGroup.cs` carries the display name, the selector prefix and the ordered list of its
scenarios, so the layout is the catalog. The class name supplies the rest of the selector:
`Issues/SearchScenario.cs` is `issues.search`.

```csharp
namespace YouTrack.DotNet.Sample.Scenarios.Issues;

public sealed class SearchScenario() : ScenarioBase(ScenarioGroup.Prefix, ScenarioGroup.Name)
{
    public override string Description => "Search a project with the search syntax and an explicit field selector.";

    public override async Task RunAsync(SampleContext context)
    {
        var issues = (await context.Api.GetIssuesAsync(
            query: $"project: {context.ProjectShortName} #Unresolved",
            fields: "$type,id,idReadable,summary,project(id,shortName)",
            top: 10,
            cancellationToken: context.CancellationToken)).Data;

        foreach (var issue in issues)
        {
            context.WriteLine($"  {issue.IdReadable}  {issue.Summary}");
        }
    }
}
```

`ScenarioBase` builds `Name` from the prefix constant and the class name and takes `Group` from the
name constant, and `IsMutating` defaults to `false`; a writing scenario overrides it. Adding a use
case means adding a file to the group's folder and one line to its `ScenarioGroup.Scenarios` list.

A writing scenario wraps the probe in `try`/`finally`, so an exception still removes what it
created:

```csharp
var issue = await context.CreateProbeIssueAsync("Comment target for the sample");

try
{
    var comment = (await context.Api.PostIssuesByIdCommentsAsync(
        issue.Id!,
        new IssueComment { Text = "Posted by the YouTrack.DotNet sample." },
        fields: "$type,id,text",
        cancellationToken: context.CancellationToken)).Data;
}
finally
{
    await context.DeleteIfPresentAsync(
        () => context.Api.DeleteIssuesByIdAsync(issue.Id!, cancellationToken: context.CancellationToken));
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

The theory enumerates `ScenarioCatalog.All` and reads each scenario's canned responses from
`Fixtures/<prefix>/<slug>.json`, mirroring the selector: `issues.search` is
`Fixtures/issues/search.json`. A scenario without a fixture fails with the path it expected, and a
test asserts the fixture tree and the catalog contain the same names, so a rename cannot leave a
stale or missing fixture behind. The runtime variables above are not needed for that run.

Three smaller suites cover what the theory does not reach: `SampleSettingsTests` pins the rule that
turns a server root into the API root, `ScenarioRunnerTests` pins the success, failure and
cancellation accounting behind the `n of m` line, and `SampleApplicationTests` pins the help,
catalog and usage exits without touching a console.

## Where the code lives

The project root holds `Program.cs`, the project file and this README; the code sits in two folders —
`Cli/` for the command line and `Scenarios/` for the use cases:

| Path | Contents |
| --- | --- |
| `samples/YouTrack.DotNet.Sample/Program.cs` | Hands the arguments to `SampleApplication`, or runs the code selection when there are none |
| `samples/YouTrack.DotNet.Sample/Cli/SampleApplication.cs` | The flow: parse, help or catalog, settings, run, exit code |
| `samples/YouTrack.DotNet.Sample/Cli/SampleClient.cs` | The composition root: `AddYouTrackApi` and the container beside the client |
| `samples/YouTrack.DotNet.Sample/Cli/SampleExitCode.cs` | The three codes a run returns: success, failed and usage |
| `samples/YouTrack.DotNet.Sample/Cli/SampleOptions.cs` | The parser, the mode it resolves to, the selection filter, the `For`/`ForGroup`/`Every` factories, `WithProject` and the usage text |
| `samples/YouTrack.DotNet.Sample/Cli/SampleSettings.cs` | The token, URL and project resolution, and the server-root/API-root rule |
| `samples/YouTrack.DotNet.Sample/Cli/ScenarioListing.cs` | The `--list` table |
| `samples/YouTrack.DotNet.Sample/Cli/ScenarioRunner.cs` | Runs the selection and turns each failure into a counted outcome |
| `samples/YouTrack.DotNet.Sample/Scenarios/ISampleScenario.cs` | The contract every use case implements |
| `samples/YouTrack.DotNet.Sample/Scenarios/ScenarioBase.cs` | Derives the selector and the group from the folder constants |
| `samples/YouTrack.DotNet.Sample/Scenarios/ScenarioCatalog.cs` | Concatenates the folders in display order |
| `samples/YouTrack.DotNet.Sample/Scenarios/SampleContext.cs` | Scratch project and probe helpers |
| `samples/YouTrack.DotNet.Sample/Scenarios/` | One folder per resource group, one file per scenario, 61 in all |
| `tests/YouTrack.DotNet.Sample.Tests/Fixtures/` | One JSON route table per scenario, mirrored by selector |
| `tests/YouTrack.DotNet.Sample.Tests/` | The stub, the fixture loader and the offline theory |

This page itself lives in `docs/samples/`, outside `docs/wiki/`, so it is published to this site
only and never to the GitHub wiki.
