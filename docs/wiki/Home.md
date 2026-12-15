# YouTrack.DotNet

A typed .NET client for the [YouTrack REST API](https://www.jetbrains.com/help/youtrack/devportal/youtrack-rest-api.html),
generated from the `specs/YouTrack_2026.3.json` OpenAPI document by a generator that ships in
this repository.

The source, releases and package metadata are on
[GitHub](https://github.com/IvanMarkitan/YouTrack.DotNet).

* **281 operations** across 18 resource groups — issues, articles, users, groups, agile boards,
  admin, and the rest of the 2026.3 surface.
* **232 models** mirroring the spec's schemas, including its `allOf` inheritance chains and
  `$type` discriminators.
* **Interface-first surface.** `YouTrackClient` implements `IYouTrackApi`, so a consumer can depend
  on the interface, and the generated `ApiEndpoints` table holds every route template once.
* **One small dependency.** The client is `HttpClient` plus `System.Text.Json`;
  `Microsoft.Extensions.Http` is used only for the optional `AddYouTrackApi` registration.
* **Checked-in sources.** `src/YouTrack.DotNet.Contracts/Models/` and `src/YouTrack.DotNet/Features/` are
  committed, so a spec change shows up as a reviewable diff instead of a build-time surprise.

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

Register the same client through dependency injection when the consumer has a container:

```csharp
var services = new ServiceCollection();
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);

await using var provider = services.BuildServiceProvider();
var api = provider.GetRequiredService<IYouTrackApi>();
```

## Start here

| Page | What it covers |
| --- | --- |
| [Getting started](Getting-Started) | Referencing the project, creating a client, first calls |
| [Upgrading](Upgrading) | Moving from 0.1.x to 0.2.0: response envelopes, errors as values, parameter records |
| [Cookbook](Cookbook) | Task-level recipes: search, create, command, comment, upload, log work |
| [Samples](https://ivanmarkitan.github.io/YouTrack.DotNet/Samples/) | The runnable console app: 61 scenarios across all 18 groups, `--list`, `--project`, `--read-only`, or a selection written in code |
| [Authentication](Authentication) | Permanent tokens, `HttpClient` ownership, secret handling |
| [Project layout](Project-Layout) | Which files are generated, which are hand-written |
| [Client internals](Client-Internals) | URL building, JSON settings, discriminators, errors, lifetime |
| [API reference](API-Reference) | All 18 groups and 281 methods |
| [Models](Models) | The 232 generated classes and their inheritance |
| [Polymorphism](Polymorphism) | How `$type` is dispatched on read and written on send |
| [Regenerating](Regenerating) | Rebuilding the client from a spec |
| [Testing](Testing) | The offline xUnit suite |
| [Troubleshooting](Troubleshooting) | 401s, empty payloads, discriminator errors |

## Publishing this wiki

The pages live in `docs/wiki/` in the repository, so they are reviewed with the code. They are
published to the [repository wiki](https://github.com/IvanMarkitan/YouTrack.DotNet/wiki), which
GitHub serves from its own git repository on the `master` branch:

```
git clone https://github.com/IvanMarkitan/YouTrack.DotNet.wiki.git
copy docs\wiki\*.md <wiki-checkout>\
cd <wiki-checkout>
git add . && git commit -m "Publish the documentation wiki" && git push
```

`Home.md` is the landing page; `_Sidebar.md` and `_Footer.md` are picked up automatically. Page
names are the file names without `.md`, so `API-Issues.md` is reachable as `API-Issues`.

The API reference and model tables are a snapshot of the generated code, rebuilt with
`python tools/generate_wiki.py`; run it after regenerating the client instead of editing
individual rows.

## Building a static site

The same pages build with MkDocs, using `mkdocs.yml` at the repository root and a hook that
rewrites the wiki-style links:

```
python -m pip install -r docs/requirements.txt
mkdocs build -f mkdocs.yml --strict
mkdocs serve -f mkdocs.yml
```

The output lands in `site/`, which is git-ignored. `--strict` turns a broken internal link into a
build failure, so run it before publishing. The `docs` job in `.github/workflows/ci.yml` runs the
same command when that workflow is dispatched, so a broken link fails there too, and the `Pages`
workflow deploys the built site to <https://ivanmarkitan.github.io/YouTrack.DotNet/> from `main`
on manual dispatch.
