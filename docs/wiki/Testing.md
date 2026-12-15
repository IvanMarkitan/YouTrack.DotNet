# Testing

The solution has two offline xUnit suites; neither needs a YouTrack instance or a token.

```
dotnet test YouTrack.DotNet.slnx
```

Expected result: **111 passed** — 22 in `tests/YouTrack.DotNet.Tests` for the client and 89 in
`tests/YouTrack.DotNet.Sample.Tests` for the sample. Every project is listed in
`YouTrack.DotNet.slnx`, so `dotnet build` builds them and `dotnet test` runs them. The generator has
its own suite in [IvanMarkitan/CSharpForge](https://github.com/IvanMarkitan/CSharpForge).

CI runs the suites in Release, then packs both packages so package validation compares the public
surface with the baseline, restores and builds the sample with `-p:UsePackageReference=true` against
those local packages, and runs `check_version.py`, `check_src.py`, `generate_wiki.py --check`, the
corpus sweep and the strict MkDocs build.

## How the tests work

`StubHttpMessageHandler` replaces the network. It records every outgoing request —
method, URI, body, content type, `Authorization` header — and returns a canned response:

```csharp
var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """[{"$type":"Issue","id":"1-1"}]""");
using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/api/") };
var client = new YouTrackClient(http);

var issues = await client.GetIssuesAsync(
    new GetIssuesParameters { Query = "project: DEMO" });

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
| `ApiError` | status code, request URI, raw body and parsed JSON reach the caller |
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
`response.IsSuccess` is false and `response.Error!.StatusCode` / `.Body` / `.Content`.

## The sample suite

`tests/YouTrack.DotNet.Sample.Tests` runs every use case in `samples/YouTrack.DotNet.Sample`
through the real `YouTrackClient` over a `StubHttpMessageHandler`, reading canned JSON from
`Fixtures/<prefix>/<slug>.json` — `issues.search` is `Fixtures/issues/search.json`. A theory over
`ScenarioCatalog.All` covers all 61 scenarios, a test asserts the fixture tree and the catalog hold
the same names so a rename cannot leave a stale file behind, and `SampleScenarioTests` also pins the
selector, read-only and code-written selections. Three smaller suites pin the server-root rule, the
runner's success/failure/cancellation accounting and the help, catalog and usage exit codes. No token
or variable is needed for any of them; the scenario table and the design of `ISampleScenario` live on
the [Samples](https://ivanmarkitan.github.io/YouTrack.DotNet/Samples/) page.

## Where the generator's tests live

The generator is pinned whole by its own suite, which moved with it to
[IvanMarkitan/CSharpForge](https://github.com/IvanMarkitan/CSharpForge): its golden document and the
three files it produces, the conformance, lint, patcher and naming tests, and the dispatch tests all
run in that repository. Run them there with `dotnet test CSharpForge.slnx`.

## What the tests do not cover

* Live behaviour — field selector semantics, permissions, rate limits.
* Concurrency or retry logic; the client has none.
* Generated code as a whole (232 models); the suite samples the shapes that are easy to break, and
  the generator's golden in the other repository pins one small document from a first line to the
  last.

When a change touches generation, change it in CSharpForge and add a test there for the shape that
changed rather than trusting the build.
