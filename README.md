<img src="docs/wiki/assets/banner.png" alt="YouTrack.DotNet — a typed .NET client for the YouTrack REST API" width="100%">

# YouTrack.DotNet

[![CI](https://img.shields.io/github/actions/workflow/status/IvanMarkitan/YouTrack.DotNet/ci.yml?branch=main&style=flat&label=CI)](https://github.com/IvanMarkitan/YouTrack.DotNet/actions/workflows/ci.yml)
[![Release](https://img.shields.io/badge/release-v0.2.0-blue?style=flat)](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.2.0)
[![NuGet](https://img.shields.io/nuget/v/YouTrack.DotNet?style=flat&logo=nuget&logoColor=white)](https://www.nuget.org/packages/YouTrack.DotNet)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![C# 14](https://img.shields.io/badge/C%23-14-239120?style=flat&logo=csharp&logoColor=white)](https://learn.microsoft.com/dotnet/csharp/)
[![License: MIT](https://img.shields.io/badge/license-MIT-yellow?style=flat)](LICENSE)

A typed .NET client for the [YouTrack REST API](https://www.jetbrains.com/help/youtrack/devportal/youtrack-rest-api.html),
generated from the `YouTrack 2026.3` OpenAPI document that ships in this repository.

`YouTrackClient` implements `IYouTrackApi`: **281 operations** across 18 resource groups and
**232 models**, on top of `HttpClient` and `System.Text.Json`. The only runtime dependency beyond
the framework is `Microsoft.Extensions.Http`, used for the optional dependency-injection
registration.

## Install

`YouTrack.DotNet` ships on this repository's private GitHub Packages feed, which
[Getting started](docs/wiki/Getting-Started.md) shows how to register once:

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0 --source github
```

Its `YouTrack.DotNet.Contracts` dependency comes with it. Publishing to nuget.org is switched off
for now, so 0.1.6 is the latest version listed there.

## Requirements

* .NET SDK 10.0 or later — the projects target `net10.0`.
* A YouTrack installation and a permanent token (see [Authentication](docs/wiki/Authentication.md)).

## Quick start

Reference the SDK project; its Contracts reference flows through, so the generated models come
with it:

```xml
<ItemGroup>
  <ProjectReference Include="..\..\src\YouTrack.DotNet\YouTrack.DotNet.csproj" />
</ItemGroup>
```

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

foreach (var issue in issues)
{
    Console.WriteLine($"{issue.IdReadable} {issue.Summary}");
}
```

With a container, `AddYouTrackApi` registers `IYouTrackApi` as a typed `HttpClient`:

```csharp
services.AddYouTrackApi(new Uri("https://youtrack.example.com/api"), token);
var api = provider.GetRequiredService<IYouTrackApi>();
```

## Repository layout

```
src/YouTrack.DotNet/              the client: hand-written HTTP plumbing plus one vertical slice per resource group under Features/
src/YouTrack.DotNet.Contracts/    domain-grouped generated models, polymorphic through the serializer's attributes
samples/YouTrack.DotNet.Sample/   61-scenario console sample on the published package: Cli/ for the command line, Scenarios/ for the use cases
tests/YouTrack.DotNet.Tests/      offline xUnit suite for the client, no server needed
tests/YouTrack.DotNet.Sample.Tests/  the sample scenarios replayed against canned JSON, no server needed
tools/*.py                        wiki generator, regeneration helpers and the retained Kiota pipeline scripts
specs/YouTrack_2026.3.json        the OpenAPI document the client is generated from
docs/wiki/                        user documentation and the generated API reference
.github/                          CI, issue/PR templates, contribution and security docs
```

The generator has its own repository, [IvanMarkitan/CSharpForge](https://github.com/IvanMarkitan/CSharpForge).
The `tools/` scripts reach a checkout of it through `CSHARPFORGE_ROOT`, falling back to the
git-ignored clone at `tools/CSharpForge`.

Generated sources are committed, so a spec change shows up as a reviewable diff. Never edit a
generated `.cs` file by hand — see [Regenerating](docs/wiki/Regenerating.md).

## Build and test

```cmd
dotnet build YouTrack.DotNet.slnx
dotnet test YouTrack.DotNet.slnx
```

The suite is offline: `StubHttpMessageHandler` replaces the network, so no YouTrack instance or
token is required.

## Regenerating the client

Point `CSHARPFORGE_ROOT` at a checkout of the generator; every command below runs the CLI from it.

```cmd
set CSHARPFORGE_ROOT=C:\src\CSharpForge
```

To pull a fresh export first, let the generator fetch and patch it:

```cmd
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- refresh --url https://youtrack.example.com/api/openapi.json --rewrite-host youtrack.example.com --redact-scopes "^perm[-:]|="
```

It writes `specs/<platform>_<version>.json`, taking the platform from `info.title` and the version
from `info.version`. `--rewrite-host` masks the authority of `servers[0].url` so the spec stays
installation-neutral, and `--redact-scopes` drops every scope its pattern matches — the example names
both spellings of a token, `perm:` and `perm-`, because the generator itself names neither and keeps
every scope when no pattern is given. The URL falls back to `OPENAPI_URL`, and `--specs <directory>`
overrides the `specs` default.

Then regenerate and refresh the wiki:

```cmd
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --namespace YouTrack.DotNet --model-domains beside
python tools/generate_wiki.py
python tools/generate_wiki.py --check
```

Output is deterministic: an unchanged spec and generator produce no `git diff`. Emitters write into
`Models.tmp` and `Features.tmp` and swap them in only after every one succeeded, so a failed run leaves
the previous tree untouched.

The document may be OpenAPI 3.0.x, 3.1.x or 3.2.x, and JSON or YAML. The loader reads 3.1 `type`
arrays such as `["string", "null"]`, `$ref` beside other schema keywords, `$ref`s to
`components/parameters`, `requestBodies`, `responses` and `pathItems`, and a `$defs` container
beside a component schema, whose members become models of their own (`Pet`'s `$defs/Tag` is
`PetTag`); it sends all five parameter locations (path, query, header, cookie and 3.2
`querystring`), the `query` method and `additionalOperations`, a request body whose representation
declares its entries with `itemSchema` (typed as the list of that entry, with its `prefixEncoding`
and `itemEncoding` read), and chooses a request or response representation from the content map.

To check a document against the official OpenAPI JSON Schema instead of generating:

```cmd
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- validate specs/YouTrack_2026.3.json
```

Pass `--validate` to the generation command to run that check first. The schemas are embedded from
spec.openapis.org for 3.0, 3.1 and 3.2; `tools/vendor_openapi_schemas.py` refreshes them in the checkout.

The run lints the document first. Errors — a missing or unsupported `openapi` version, a `$ref` that
does not resolve, two schemas that map to one C# type, a schema, parameter, response, request body,
media type or `servers` block that is not the object or array it must be — stop it with exit code 2 and
nothing is written. Warnings are printed and generation continues; the checked-in export reports none.
Fixable shapes are repaired in memory before generation, so a dirty spec still produces a client while
the file on disk stays untouched. Anything unexpected during emission is reported as
`error: <spec>: could not be generated: …` with the same exit code, never a stack trace.

## Documentation

Start at [docs/wiki/Home.md](docs/wiki/Home.md). [Cookbook](docs/wiki/Cookbook.md) has task-level
recipes, and [Client internals](docs/wiki/Client-Internals.md) explains what the hand-written
plumbing does with a call. The API pages, model table and sidebar are rebuilt by
`tools/generate_wiki.py`; the prose pages are edited by hand.

The same pages build as a static site with MkDocs:

```cmd
python -m pip install -r docs/requirements.txt
mkdocs build -f mkdocs.yml --strict
mkdocs serve -f mkdocs.yml
```

The rendered site lands in `site/`; the wiki-style links (`Getting-Started`) are rewritten to
Markdown links by `tools/mkdocs_hooks.py` during the build. The `Pages` workflow deploys it to
<https://ivanmarkitan.github.io/YouTrack.DotNet/> when it is run from the Actions tab; nothing
deploys automatically.

## Contributing

Read [CONTRIBUTING.md](.github/CONTRIBUTING.md). For security issues, follow
[SECURITY.md](.github/SECURITY.md) instead of opening a public issue.

## License

[MIT](LICENSE) © Ivan Markitan.
