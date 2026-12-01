# Testing

The client has an offline xUnit suite; no YouTrack instance or token is needed.

```
dotnet test YouTrack.DotNet.slnx
```

Expected result: **13 passed**. The project is `tests/YouTrack.DotNet.Tests`, listed in
`YouTrack.DotNet.slnx`, so `dotnet build` builds it and `dotnet test` runs it.

## How the tests work

`StubHttpMessageHandler` replaces the network. It records every outgoing request —
method, URI, body, content type, `Authorization` header — and returns a canned response:

```csharp
var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """[{"$type":"Issue","id":"1-1"}]""");
var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/api/") };
using var client = new YouTrackClient(http);

var issues = await client.GetIssuesAsync(query: "project: DEMO");

Assert.Equal("/api/issues", Assert.Single(handler.Requests).Uri.AbsolutePath);
```

Because the handler is a real `HttpMessageHandler`, the client's own URI building, serialization
and deserialization all run; only the socket is stubbed.

## What is covered

| Behaviour | Why it matters |
| --- | --- |
| Escaped query string | `query`, `fields`, `$skip` and `$top` must reach the server verbatim |
| Path escaping | `DEMO 1/2` becomes `DEMO%201%2F2` instead of a different route |
| Embedded `fields` defaults | a call without a selector still returns a useful payload |
| Null-skipping request bodies | generated models have many nullables; the body must stay minimal |
| Late `$type` dispatch | the live server puts the discriminator last |
| Missing `$type` fallback | field selectors can omit it; deserialization must not throw |
| Empty response body | delete-style responses and empty collections |
| `YouTrackApiException` | status code, request URI and raw body reach the caller |
| Base address normalization | a base URL without a trailing slash must not drop `api` |
| Bearer header | the wrapped `HttpClient`'s header reaches the request |
| Interface implementation | `YouTrackClient` must stay assignable to `IYouTrackApi` |
| Route table | `ApiEndpoints` constants must match the generated paths |
| DI registration | `AddYouTrackApi` must set the base address and bearer token |

`SdkConventionTests` holds the three convention checks: the interface, the route table and the
`AddYouTrackApi` registration. It resolves `IYouTrackApi` from a `ServiceCollection` and proves the
typed `HttpClient` sends the base address and `Authorization` header.

## Adding a test

1. Pick the generated method and the JSON the server would return.
2. Build a client over a `StubHttpMessageHandler` with `https://example.test/api/`.
3. Call the method, then assert on `handler.Requests` and on the returned model.

Assert request URLs with `request.Uri.AbsoluteUri`, not `ToString()`: `ToString()` decodes
percent-escapes for display (`%20` becomes a space) and would hide an encoding regression.

For a failed call, pass the status code and body to the handler and assert
`YouTrackApiException.StatusCode` / `ResponseBody`.

## What the tests do not cover

* Live behaviour — field selector semantics, permissions, rate limits.
* Concurrency or retry logic; the client has none.
* Generated code as a whole (232 models); the suite samples the shapes that are easy to break.

When a change touches generation, add a test for the shape that changed rather than trusting the
build.