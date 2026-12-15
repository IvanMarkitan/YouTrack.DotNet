# Upgrading from 0.1.x to 0.2.0

0.2.0 is the first release that changes the public surface. It keeps the same 281 operations and
232 models, but changes how operations return, how failures surface, how long parameter lists are
grouped and how a client is created.

## Update the package

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0
```

`YouTrack.DotNet.Contracts` flows through as before. The package still targets `net10.0`.

## Return values now use `ApiResponse`

In 0.1.x a generated method returned the payload directly:

```csharp
var issue = await client.GetIssuesByIdAsync("DEMO-1");
var issues = await client.GetIssuesAsync(query: "project: DEMO");
```

In 0.2.0 every generated method returns an envelope: `ApiResponse<T>` for an operation with a body
and `ApiResponse` for one without a body, such as a `DELETE`. Read the payload from `Data`:

```csharp
var issue = (await client.GetIssuesByIdAsync("DEMO-1")).Data;
var issues = (await client.GetIssuesAsync(
    new GetIssuesParameters { Query = "project: DEMO" })).Data;
```

`Data` throws `InvalidOperationException` when the envelope carries a failure. Read `IsSuccess` or
`Error` first whenever a call may fail. A bodyless operation that used to return `Task` now returns
`Task<ApiResponse>`, so assign or check its response if a failure needs to be observed:

```csharp
var deleted = await client.DeleteIssuesByIdAsync("DEMO-1");
if (!deleted.IsSuccess)
{
    Console.WriteLine(deleted.Error!.Body);
}
```

The envelope also exposes `StatusCode`, `Headers`, `RequestUri`, `Next` (the `rel="next"` link),
`RetryAfter` and `FollowAsync` for paging. See [Troubleshooting](Troubleshooting#reading-errors) for
the error surface.

## Failures are returned, not thrown

0.1.x threw `YouTrackApiException` for a non-success status; that type is removed in 0.2.0. A
non-success status now fills `ApiResponse.Error` with an `ApiError`, and the method returns normally.
Transport failures, cancellation and serialization errors still throw.

Before:

```csharp
try
{
    var issue = await client.GetIssuesByIdAsync("DEMO-404");
}
catch (YouTrackApiException exception)
{
    Console.WriteLine($"{exception.StatusCode}: {exception.ResponseBody}");
}
```

After:

```csharp
var response = await client.GetIssuesByIdAsync("DEMO-404");
if (!response.IsSuccess)
{
    var error = response.Error!;
    Console.WriteLine($"{error.StatusCode}: {error.Body}");
    Console.WriteLine(error.Content); // the same body parsed as JSON
}
```

`YouTrackApiException.StatusCode` maps to `ApiError.StatusCode`, `RequestUri` to
`ApiError.RequestUri`, and `ResponseBody` to `ApiError.Body` (raw text) or `ApiError.Content`
(parsed JSON).

## Parameter records and the request hook

Operations that carried four or more query or header parameters as separate optional arguments in
0.1.x now take a `<Operation>Parameters` record. For example, `GetIssuesAsync(query: ..., skip: ...,
top: ...)` becomes:

```csharp
var issues = (await client.GetIssuesAsync(
    new GetIssuesParameters
    {
        Query = "project: DEMO",
        Fields = "$type,id,idReadable,summary",
        Skip = 100,
        Top = 50,
    })).Data;
```

Every method also takes an optional `Action<HttpRequestMessage>? configureRequest` hook before the
optional `CancellationToken`, so the request can be amended after the client has built it:

```csharp
var response = await client.GetIssuesAsync(
    new GetIssuesParameters { Query = "project: DEMO" },
    configureRequest: request => request.Headers.Add("X-Trace", "trace-id"),
    cancellationToken: ct);
```

When skipping the hook and passing a cancellation token, keep the named `cancellationToken:`
argument: the hook now occupies the position before it.

## Client construction and lifetime

0.1.6 offered both `YouTrackClient(HttpClient)` and `YouTrackClient(string baseUrl, string
permanentToken)`, with the second constructor creating and owning its own `HttpClient`. It also
implemented `IDisposable`. 0.2.0 has only `YouTrackClient(HttpClient)`, does not set the bearer
header, and does not own or dispose the `HttpClient`; the class is no longer `IDisposable`.

Before:

```csharp
using var client = new YouTrackClient("https://youtrack.example.com/api", token);
```

After:

```csharp
var http = new HttpClient { BaseAddress = new Uri("https://youtrack.example.com/api/") };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

var client = new YouTrackClient(http);
// Dispose http yourself when you are finished with it.
```

Or let the container build both:

```csharp
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);
```

`AddYouTrackApi` keeps the same call shape as in 0.1.6; it now attaches the bearer token through a
message handler instead of setting `DefaultRequestHeaders` on the typed client. If existing code
had `using var client = ...` around a `YouTrackClient` constructed from `HttpClient`, drop the
`using` on the client and keep ownership of `http`.

## Quick checklist

1. Update the package reference to `0.2.0`.
2. Read `.Data` from calls that use the response body, and check `IsSuccess` where a failure is
   possible.
3. Replace `catch (YouTrackApiException)` with an `Error` check.
4. Convert long optional argument lists to the matching `<Operation>Parameters` record.
5. Replace `new YouTrackClient(baseUrl, token)` with a configured `HttpClient` or `AddYouTrackApi`,
   and remove `using` from the client while keeping disposal of your own `HttpClient`.

For the unchanged call recipes see the [Cookbook](Cookbook), and for the complete surface see the
[API reference](API-Reference).
