# Cookbook

Task-level recipes built from the generated operations. Each one assumes a client that is already
configured — see [Getting started](Getting-Started) for the constructor and
[Authentication](Authentication) for the token:

```csharp
var http = new HttpClient { BaseAddress = new Uri("https://youtrack.example.com/api/") };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

var client = new YouTrackClient(http);
IYouTrackApi api = client;
```

Every method takes a `CancellationToken` last, after an optional `configureRequest` hook that can
amend the `HttpRequestMessage` before it is sent; the examples pass `ct` where they loop. Method
signatures and the full parameter list of each group are in the [API reference](API-Reference).

## Find issues

`GET /issues` is also the search endpoint: the `query` parameter uses YouTrack's search syntax, and
`fields` decides what comes back. `#Unresolved` is the built-in unresolved predicate.

```csharp
var issues = (await api.GetIssuesAsync(
    new GetIssuesParameters
    {
        Query = "project: DEMO #Unresolved",
        Fields = "$type,id,idReadable,summary,project(id,shortName),customFields(name,value(name))",
        Top = 50,
    })).Data;

foreach (var issue in issues)
{
    Console.WriteLine($"{issue.IdReadable}  {issue.Summary}");
}
```

The `/search` group only exposes `PostSearchAssistAsync` for query completion; run the search
itself through `GetIssuesAsync`.

## Read one issue

Use the readable id (`DEMO-1`) or the database id (`1-1`). Requesting a narrow selector keeps the
response small; properties you do not select are `null`, not an error.

```csharp
var issue = (await api.GetIssuesByIdAsync(
    "DEMO-1",
    fields: "$type,id,idReadable,summary,description,created,updated,project(id,shortName),reporter(login)")).Data;

Console.WriteLine(issue.Summary);
```

## Page through a result set

Collection operations accept `Skip` and `Top`, sent as `$skip` and `$top`. Loop until a page comes
back shorter than the page size:

```csharp
const int pageSize = 100;
var all = new List<Issue>();

for (var skip = 0; ; skip += pageSize)
{
    var page = (await api.GetIssuesAsync(
        new GetIssuesParameters
        {
            Query = "project: DEMO",
            Fields = "$type,id,idReadable,summary",
            Skip = skip,
            Top = pageSize,
        },
        cancellationToken: ct)).Data;

    all.AddRange(page);
    if (page.Count < pageSize)
    {
        break;
    }
}
```

The server may cap `$top` and return fewer rows than asked; a page smaller than `pageSize` is only
a reliable stop signal when your `pageSize` is within the server's limit. If the result set mutates
while you page, rows can shift between pages — sort by a stable field if that matters.

## Create an issue

Set `project` and `summary` at minimum; `description`, `visibility` and the other writable members
are sent only when non-null. Custom fields are applied with a command afterwards (see below),
which is how YouTrack itself models field changes.

```csharp
var created = (await api.PostIssuesAsync(
    new Issue
    {
        Project = new Project { Id = projectId },
        Summary = "Checkout fails on Safari",
        Description = "Steps:\n1. Open the cart\n2. Press Pay",
    },
    fields: "$type,id,idReadable,summary")).Data;

Console.WriteLine($"Created {created.IdReadable}");
```

To resolve `projectId` from a short name:

```csharp
var projects = (await api.GetAdminProjectsAsync(fields: "id,shortName,name")).Data;
var project = projects.Single(p => p.ShortName == "DEMO");
```

`GET /admin/projects` needs read access to project administration. If the token does not have it,
take the project id from an existing issue instead:

```csharp
var sample = (await api.GetIssuesAsync(
    new GetIssuesParameters { Query = "project: DEMO", Top = 1, Fields = "project(id)" })).Data;
var projectId = sample[0].Project!.Id!;
```

## Change fields with a command

State, assignee, priority and custom fields are changed by running a command, not by posting the
issue back. `CommandList.Query` holds the command text; `Issues` holds the targets; `Comment` is
added in the same operation.

```csharp
var result = (await api.PostCommandsAsync(
    new CommandList
    {
        Query = "State Fixed",
        Issues = [new Issue { Id = issueId }],
        Comment = "Verified on staging.",
        Silent = true,
    },
    fields: "$type,commands(description,error),issues(id,idReadable)")).Data;

foreach (var command in result.Commands ?? [])
{
    if (command.Error == true)
    {
        Console.WriteLine($"Command failed: {command.Description}");
    }
}
```

The same shape updates many issues at once — put every target in `Issues`. An illegal transition is
usually reported as `error` on the parsed command rather than as an HTTP failure; a permission
problem comes back as a failed envelope.

`Silent = true` suppresses notifications from the command. The query parameters named
`muteUpdateNotifications` do the same for a single request without setting it in the body.

## Comment on an issue

```csharp
var comment = (await api.PostIssuesByIdCommentsAsync(
    "DEMO-1",
    new IssueComment { Text = "Reproduced with the 2026.3 build." },
    fields: "$type,id,text,created,author(login)")).Data;
```

Edit or delete with `PostIssuesByIdCommentsByIssueCommentIdAsync` and
`DeleteIssuesByIdCommentsByIssueCommentIdAsync`; list them with `GetIssuesByIdCommentsAsync`.

## Upload an attachment

The only multipart operation takes the stream and the file name; the stream stays yours.

```csharp
await using var file = File.OpenRead("screenshot.png");

var attachments = (await api.PostIssuesByIdAttachmentsAsync(
    "DEMO-1",
    file,
    Path.GetFileName(file.Name),
    fields: "$type,id,name,size,mimeType,url")).Data;
```

Delete one with `DeleteIssuesByIdAttachmentsByIssueAttachmentIdAsync`.

## Log work

Work items are created through the issue's time-tracking sub-resource. `duration.minutes` is the
amount to record; `date` is an epoch-milliseconds timestamp.

```csharp
var workItem = (await api.PostIssuesByIdTimeTrackingWorkItemsAsync(
    "DEMO-1",
    new IssueWorkItem
    {
        Text = "Investigated the Safari failure.",
        Duration = new DurationValue { Minutes = 90 },
        Date = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
    },
    fields: "$type,id,text,date,duration(minutes,presentation),author(login)")).Data;
```

The default selector for work items requests only `duration(id)`, so pass `fields` explicitly when
you need `minutes` or `presentation` back. Use `GetWorkItemsAsync` to report across issues: it
filters by `query`, `author`, `creator`, date ranges and `created`/`updated` ranges.

## Tag an issue

Tags are attached per issue; the tag is matched or created by name.

```csharp
var tag = (await api.PostIssuesByIdTagsAsync("DEMO-1", new Tag { Name = "regression" })).Data;

await api.DeleteIssuesByIdTagsByTagIdAsync("DEMO-1", tag.Id!);
```

## Delete an issue

```csharp
var response = await api.DeleteIssuesByIdAsync("DEMO-1");
```

Deletes return `Task<ApiResponse>`, not a body. A missing issue comes back as `404 NotFound` with
`IsSuccess` false, so the call does not silently succeed.

## Handle failures

A non-success status returns the envelope with an `ApiError`; nothing throws. The raw body is where
YouTrack explains what it disliked, and `Content` is that body already parsed.

```csharp
using System.Net;

var response = await api.PostCommandsAsync(new CommandList
{
    Query = "State Done",
    Issues = [new Issue { Id = issueId }],
});

if (response.StatusCode == HttpStatusCode.NotFound)
{
    Console.WriteLine($"Issue disappeared: {response.Error!.RequestUri}");
}
else if (!response.IsSuccess)
{
    Console.WriteLine($"{response.Error!.StatusCode}: {response.Error.Body}");
    throw new InvalidOperationException(response.Error.Message);
}
```

`OperationCanceledException` means the token fired or `HttpClient.Timeout` elapsed; it is not turned
into an envelope. See [Troubleshooting](Troubleshooting#reading-errors) for the status table.

## Test a recipe offline

The library has no test double of its own, but the test project's `StubHttpMessageHandler` is the
pattern to copy: it records the request and returns canned JSON, so the real URI building,
serialization and deserialization run. See [Testing](Testing) for the harness and for the
`AbsoluteUri` rule when asserting URLs.