# YouTrack.DotNet

A typed .NET client for the [YouTrack REST API](https://www.jetbrains.com/help/youtrack/devportal/youtrack-rest-api.html),
generated from the `YouTrack 2026.3` OpenAPI document. `YouTrackClient` implements `IYouTrackApi`
with **281 operations** across 18 resource groups and **232 models**, on `HttpClient` and
`System.Text.Json`. Its only runtime dependency beyond the framework is `Microsoft.Extensions.Http`,
used for the optional dependency-injection registration.

## Install

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0
```

The `YouTrack.DotNet.Contracts` package comes with it, so the generated model types are available
without a second reference.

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
        Fields = "$type,id,idReadable,summary,project(id,name)",
    })).Data;

foreach (var issue in issues)
{
    Console.WriteLine($"{issue.IdReadable} {issue.Summary}");
}
```

## Documentation

* Documentation site: <https://ivanmarkitan.github.io/YouTrack.DotNet/>
* Source, issues and releases: <https://github.com/IvanMarkitan/YouTrack.DotNet>

## License

MIT — see [LICENSE](https://github.com/IvanMarkitan/YouTrack.DotNet/blob/main/LICENSE).
