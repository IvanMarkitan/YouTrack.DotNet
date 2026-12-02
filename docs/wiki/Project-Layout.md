# Project layout

```
specs/YouTrack_2026.3.json            OpenAPI 3.0.1 document the client is generated from
YouTrack.DotNet.slnx                 contracts, client, sample and tests
src/
├── YouTrack.DotNet.Contracts/
│   ├── YouTrack.DotNet.Contracts.csproj  net10.0, no package references
│   ├── YouTrackDiscriminatorAttribute.cs hand-written $type attribute
│   └── Models/                         232 generated files, one per schema
└── YouTrack.DotNet/
    ├── YouTrack.DotNet.csproj         net10.0; references Contracts and Microsoft.Extensions.Http
    ├── YouTrackClient.cs              hand-written HTTP plumbing (partial class)
    ├── YouTrackApiException.cs        hand-written error type
    ├── YouTrackDiscriminator.cs       hand-written $type converter and serializer options
    ├── YouTrackServiceCollectionExtensions.cs   hand-written AddYouTrackApi registration
    └── Generated/                     18 resource groups plus the route table and interface
        ├── YouTrackClient.<Group>.g.cs
        ├── ApiEndpoints.g.cs          route templates, one nested class per group
        └── IYouTrackApi.g.cs          the interface the client implements
samples/YouTrack.DotNet.Sample/
├── YouTrack.DotNet.Sample.csproj  package reference by default; UseProjectReference builds against src/
├── Program.cs                      entry point; with no arguments it runs the selection written there
├── Cli/                            application, options, settings, client, listing and runner
└── Scenarios/                      61 use cases in 18 folders, plus ISampleScenario and ScenarioBase
tests/YouTrack.DotNet.Tests/        offline xUnit suite for the client
tests/YouTrack.DotNet.Sample.Tests/ the sample scenarios replayed against canned JSON
tools/YouTrack.DotNet.Generator/    the generator (net10.0 console app, no NuGet)
tools/generate_wiki.py              rebuilds the reference pages under docs/wiki/
docs/wiki/                          this documentation
.github/                            CI workflow, issue and pull-request templates, contribution docs
```

## Generated versus hand-written

Only two directories are regenerated: `src/YouTrack.DotNet.Contracts/Models/` and
`src/YouTrack.DotNet/Generated/`. Everything else is maintained by hand and survives a regeneration run.

| Path | Owner | Notes |
| --- | --- | --- |
| `src/YouTrack.DotNet.Contracts/Models/*.g.cs` | generator | deleted and rewritten on every run |
| `src/YouTrack.DotNet/Generated/YouTrackClient.<Group>.g.cs` | generator | deleted and rewritten on every run |
| `src/YouTrack.DotNet/Generated/ApiEndpoints.g.cs` | generator | route templates, one nested class per resource group |
| `src/YouTrack.DotNet/Generated/IYouTrackApi.g.cs` | generator | `IYouTrackApi`, the typed surface the client implements |
| `src/YouTrack.DotNet.Contracts/YouTrackDiscriminatorAttribute.cs` | hand | the `$type` attribute the models carry |
| `src/YouTrack.DotNet/YouTrackClient.cs` | hand | base URL, bearer header, URI and query building, JSON, error mapping |
| `src/YouTrack.DotNet/YouTrackApiException.cs` | hand | status code, request URI, raw body |
| `src/YouTrack.DotNet/YouTrackDiscriminator.cs` | hand | converter factory and serializer options |
| `src/YouTrack.DotNet/YouTrackServiceCollectionExtensions.cs` | hand | `AddYouTrackApi` typed-client registration |
| `src/YouTrack.DotNet.Contracts/YouTrack.DotNet.Contracts.csproj` | hand | target framework, nullable, implicit usings |
| `src/YouTrack.DotNet/YouTrack.DotNet.csproj` | hand | Contracts reference, `Microsoft.Extensions.Http` |

Never edit a `.g.cs` file: the next generation deletes it. If the output is wrong, fix the
generator (see [Regenerating](Regenerating)).

## What is in the client's hand-written half

* `DefaultBaseUrl` — the installation the spec was exported from.
* Two constructors — one owns its `HttpClient`, one wraps yours.
* `BuildUri(relativePath, query)` — appends `?key=value` pairs and percent-encodes both sides with
  `Uri.EscapeDataString`, which is why `$skip` survives as `%24skip` and `$type,id` as
  `%24type%2Cid`.
* `BuildPath(template, values)` — fills the `{name}` placeholders of an `ApiEndpoints` template
  with already-escaped values, in placeholder order.
* `JsonBody<T>` — serializes with the shared options and `application/json`.
* `SendAsync<T>` — sends, reads the payload, maps a non-success status to
  `YouTrackApiException`, and deserializes with the shared options. A whitespace-only payload
  yields `default` instead of a JSON error.
* `Dispose` — disposes the `HttpClient` only when the client created it.

## The generator

`tools/YouTrack.DotNet.Generator` is a plain console app with these files:

| File | Responsibility |
| --- | --- |
| `Program.cs` | validates `<spec> <sdk-directory> [contracts-directory]`, clears `src/YouTrack.DotNet.Contracts/Models` and `src/YouTrack.DotNet/Generated`, reports counts |
| `Spec.cs` | loads the document with `JsonDocument`, flattens paths and operations, keeps bodies, responses and discriminator maps |
| `ModelEmitter.cs` | emits one class per schema into Contracts: type mapping, `allOf` inheritance, discriminator attributes, property de-duplication |
| `OperationPlan.cs` | shared signature plan plus the global method-name assignment used by both emitters |
| `ClientEmitter.cs` | emits one partial class per first path segment: method naming, parameter de-duplication, request/response shapes |
| `ApiEndpointsEmitter.cs` | emits the route table, one nested class per first path segment |
| `InterfaceEmitter.cs` | emits `IYouTrackApi` from the same operation plans as the client |
| `CodeWriter.cs`, `Naming.cs` | indentation and identifier/XML/literal helpers |

Output is deterministic: the same spec produces byte-identical files, so `git diff` after a
regeneration is empty unless the spec or the generator changed.

## One solution

`YouTrack.DotNet.slnx` at the repository root is the only build entry point. It lists the contracts
and client projects under `src/`, the `samples/YouTrack.DotNet.Sample/` sample and the tests under
`tests/`. Use it for `dotnet build` and `dotnet test`; the CI workflow in
`.github/workflows/ci.yml` runs the same commands plus `python tools/generate_wiki.py --check`.

`samples/YouTrack.DotNet.Sample/` is the only runnable sample; the Kiota demos that used to live
under `samples/` were deleted with the client. Inside it, `Cli/` holds the command line — options,
settings, the composition root, the listing and the runner — while `Scenarios/` holds the harness
(`ISampleScenario`, `ScenarioBase`, `SampleContext`, `ScenarioCatalog`) beside one folder per
resource group. The project file consumes the published `YouTrack.DotNet` package, and
`-p:UseProjectReference=true` builds the sample against `src/` instead, so a local client change can
be exercised before it is released. `tests/` holds the client suite and a second project that replays
every sample scenario against canned JSON.
