# Getting started

## Requirements

* .NET 10 (`net10.0`) — the client uses collection expressions and nullable reference types.
* A YouTrack installation and a permanent token (see [Authentication](Authentication)).

## Install the package

`YouTrack.DotNet` 0.2.0 is published to this repository's private GitHub Packages feed. Publishing
to nuget.org is switched off for now, so 0.1.6 is the latest version listed there. Register the feed
once — this writes the credentials to your user-level `NuGet.Config` rather than to a file in the
repository:

```cmd
dotnet nuget add source "https://nuget.pkg.github.com/IvanMarkitan/index.json" --name github --username YOUR_GITHUB_USERNAME --password YOUR_PAT --store-password-in-clear-text
```

The token needs the `read:packages` scope; the package is then added with `--source github`:

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0 --source github
```

Its `YouTrack.DotNet.Contracts` dependency flows through, so the generated model types are
available without a second entry.

From nuget.org, drop `--source github`; 0.1.6 and earlier are listed there:

```cmd
dotnet add package YouTrack.DotNet --version 0.1.6
```

If you would rather check a `nuget.config` into a consuming repository, point it at the feed and
keep the secret out of source control:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="github" value="https://nuget.pkg.github.com/IvanMarkitan/index.json" />
  </packageSources>
  <packageSourceCredentials>
    <github>
      <add key="Username" value="YOUR_GITHUB_USERNAME" />
      <add key="ClearTextPassword" value="YOUR_PAT" />
    </github>
  </packageSourceCredentials>
</configuration>
```

To work from source instead, reference the project directly. `dotnet build YouTrack.DotNet.slnx`
builds the contracts, client, sample and tests.

```xml
<ItemGroup>
  <ProjectReference Include="..\..\src\YouTrack.DotNet\YouTrack.DotNet.csproj" />
</ItemGroup>
```

## The client object

`YouTrackClient` is a `sealed partial class`: the hand-written half owns the HTTP plumbing, and
the generated half adds one method per operation. It is thread-safe for concurrent calls as long
as you use it that way with a single instance, because it only wraps `HttpClient`.

The client owns nothing, so it has a single constructor that wraps an `HttpClient` you created
and configure:

```csharp
var http = new HttpClient { BaseAddress = new Uri("https://youtrack.example.com/api/") };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", permanentToken);
var client = new YouTrackClient(http);
```

You keep ownership and disposal of `http`, and the client uses its `BaseAddress` when one is set,
otherwise `DefaultBaseUrl`. For the base-address-and-token pair in one call, register the client
through dependency injection instead — see below.

The base address is normalized to end with `/`, so `https://host/api` and `https://host/api/`
behave identically. `YouTrackClient.DefaultBaseUrl` is the API root published by the bundled
spec (`https://youtrack.example.com/api/`); pass your own URL in almost every case.

## The API interface

`YouTrackClient` implements `IYouTrackApi`, which declares the same 281 operations. Use the
interface when a consumer should not depend on the concrete class:

```csharp
var client = new YouTrackClient(http);
IYouTrackApi api = client;

var me = await api.GetUsersMeAsync();
Console.WriteLine(me.Data.Login);
```

Every route is also a constant on `ApiEndpoints`, grouped by resource. The generated client builds
its URLs from those constants, so each path is declared once:

```csharp
Assert.Equal("issues/{id}/attachments", ApiEndpoints.Issues.ByIdAttachments);
```

## Dependency injection

`AddYouTrackApi` registers `IYouTrackApi` as a typed `HttpClient` and configures the base address
and bearer token. It is in the `YouTrack.DotNet` assembly and uses `Microsoft.Extensions.Http`, which
the project already references.

```csharp
var services = new ServiceCollection();
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);

await using var provider = services.BuildServiceProvider();
var api = provider.GetRequiredService<IYouTrackApi>();
```

The base address is the API root; `AddYouTrackApi` does not add `/api` for you. The returned
`IHttpClientBuilder` accepts the usual handler, retry and logging configuration.

## First call

```csharp
var me = await client.GetUsersMeAsync();
Console.WriteLine($"{me.Data.Login} ({me.Data.Id})");
```

`GetUsersMeAsync` is `GET /users/me`. Every operation answers an `ApiResponse` envelope: an
`ApiResponse<T>` carries the deserialized body in `Data` beside `StatusCode`, `Headers`, `IsSuccess`
and `Error`, and a response with no body gives the non-generic `ApiResponse`. So a caller reads the
payload through `Data` and the status through the same object, without a special case per response
kind. A non-success status leaves `Data` unreadable — it throws — and puts the details in `Error`.

## Field selectors

YouTrack returns only the fields you ask for. The generator embeds the spec's `fields` default in
each signature, so a call without a selector still returns a usable payload. An operation that
carries four or more query and header parameters takes one `<Operation>Parameters` record instead of
a long argument list — `GetIssuesAsync` takes `GetIssuesParameters` — and the default sits on that
record's `Fields` member:

```csharp
// Uses the embedded selector: id, summary, project, reporter, customFields, ...
var issues = (await client.GetIssuesAsync(new GetIssuesParameters { Query = "project: DEMO" })).Data;

// Narrower payload, faster response.
var slim = (await client.GetIssuesAsync(new GetIssuesParameters
{
    Query = "project: DEMO",
    Fields = "$type,id,idReadable,summary",
})).Data;
```

Set `Fields` explicitly when you need a property the default does not include — for example
`Fields = "id,description"` to fetch issue descriptions. Setting it to `null` sends no selector and
lets the server pick its own default.

An operation below the threshold still takes its query and header parameters as direct arguments,
such as `GetIssuesByIdAsync("DEMO-1", fields: "id,summary")`; the [API reference](API-Reference)
shows which shape each method has.

## Paging

Collection operations that the spec marks as pageable accept `Skip` and `Top`. They are sent as
`$skip` and `$top`, and only when set:

```csharp
var page = (await client.GetIssuesAsync(new GetIssuesParameters
{
    Query = "project: DEMO",
    Skip = 100,
    Top = 50,
})).Data;
```

`Skip`/`Top` are `int?`, so leaving them out (rather than setting `0`) is what keeps the query
string clean.

## Sending a body

Request bodies are typed models. Nulls are omitted, so you only send what you set:

```csharp
var created = (await client.PostIssuesAsync(new Issue
{
    Project = new Project { Id = "0-0" },   // project database id
    Summary = "Created from YouTrack.DotNet",
    Description = "Body set through the generated model.",
})).Data;
```

This serializes to `{"project":{"id":"0-0"},"summary":"...","description":"..."}` — no `null`
members, no `$type` on a plain `Issue`.

## Uploads

The single multipart operation is `PostIssuesByIdAttachmentsAsync`. It takes a stream and a file
name and posts them as `files[0]`:

```csharp
await using var file = File.OpenRead("screenshot.png");
var attachments = (await client.PostIssuesByIdAttachmentsAsync(
    "DEMO-1",
    file,
    "screenshot.png")).Data;
```

## Cancellation and errors

Every method takes an optional `Action<HttpRequestMessage>? configureRequest` before an optional
`CancellationToken` last. The hook runs once the message carries its URL, headers, cookie and body,
so it can amend any of them before the request is sent. A non-success status returns the envelope
with an `Error` instead of throwing, so read `IsSuccess` before `Data`:

```csharp
var response = await client.GetIssuesAsync(new GetIssuesParameters { Query = "project: DEMO" });
if (!response.IsSuccess)
{
    Console.Error.WriteLine(response.Error!.Message);
    return;
}

foreach (var issue in response.Data)
{
    Console.WriteLine(issue.IdReadable);
}
```

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
var issues = (await client.GetIssuesAsync(
    new GetIssuesParameters { Query = "project: DEMO" },
    cancellationToken: cts.Token)).Data;
```
