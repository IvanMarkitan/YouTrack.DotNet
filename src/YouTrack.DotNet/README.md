# YouTrack.DotNet

The client package of the repository: a typed .NET client for the
[YouTrack REST API](https://www.jetbrains.com/help/youtrack/devportal/youtrack-rest-api.html),
generated from the checked-in `YouTrack 2026.3` OpenAPI document and built on `HttpClient` and
`System.Text.Json`. `YouTrackClient` implements `IYouTrackApi` with **281 operations** across 18
resource groups and **232 models**.

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0
```

`YouTrack.DotNet.Contracts` is referenced by this package and comes with it, so the generated model
types are available without a second reference.

## Quick start

```csharp
using System.Net.Http.Headers;
using YouTrack.DotNet;
using YouTrack.DotNet.Contracts;

var http = new HttpClient { BaseAddress = new Uri("https://youtrack.example.com/api/") };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

var client = new YouTrackClient(http);

var issues = (await client.GetIssuesAsync(
    new GetIssuesParameters
    {
        Query = "project: DEMO #Unresolved",
        Fields = "$type,id,idReadable,summary",
    })).Data;
```

With a container, `AddYouTrackApi` registers `IYouTrackApi` as a typed `HttpClient`:

```csharp
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);
var api = provider.GetRequiredService<IYouTrackApi>();
```

## Layout

| Path | Owner | Notes |
| --- | --- | --- |
| `YouTrackClient.cs` | hand-written | base URL, bearer header, URI and query building, JSON, failure mapping |
| `Transport/` | hand-written | `ApiResponse`, `ApiError` and the bearer-token handler |
| `YouTrackJson.cs` | hand-written | serializer options, resolved by the generated context |
| `YouTrackSecuritySchemes.cs`, `YouTrackServiceCollectionExtensions.cs` | hand-written | `AddYouTrackApi` typed-client registration |
| `Features/Shared/` | generated | the partial `ApiEndpoints` and `IYouTrackApi` declarations, parameter defaults and the serializer context |
| `Features/<Group>/` | generated | 18 vertical slices: each group's methods on `YouTrackClient`, endpoints and interface members |

Only `Features/` is regenerated; every other file is maintained by hand and survives a regeneration
run. Never edit a generated `.cs` file — see [Regenerating](../../docs/wiki/Regenerating.md).

## Documentation

* [Home](../../docs/wiki/Home.md) — documentation index
* [Client internals](../../docs/wiki/Client-Internals.md) — what the hand-written plumbing does with a call
* [Cookbook](../../docs/wiki/Cookbook.md) — task-level recipes
* [Polymorphism](../../docs/wiki/Polymorphism.md) — how the generated models are serialized
* [Repository README](../../README.md) — build, test and regeneration commands
