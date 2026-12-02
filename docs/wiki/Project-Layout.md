# Project layout

```
specs/YouTrack_2026.3.json            OpenAPI 3.0.1 document the client is generated from
YouTrack.DotNet.slnx                 contracts, client, sample and tests
src/
├── YouTrack.DotNet.Contracts/
│   ├── YouTrack.DotNet.Contracts.csproj  net10.0, no package references
│   ├── YouTrackDiscriminatorAttribute.cs hand-written $type attribute
│   └── Models/<Domain>/                232 generated files, grouped by domain
└── YouTrack.DotNet/
    ├── YouTrack.DotNet.csproj         net10.0; references Contracts and Microsoft.Extensions.Http
    ├── YouTrackClient.cs              hand-written HTTP plumbing (partial class)
    ├── YouTrackApiException.cs        hand-written error type
    ├── YouTrackDiscriminator.cs       hand-written $type converter and serializer options
    ├── YouTrackServiceCollectionExtensions.cs   hand-written AddYouTrackApi registration
    └── Features/                      one vertical slice per resource group
        ├── Shared/ApiSurface.g.cs     the partial ApiEndpoints and IYouTrackApi declarations
        └── <Group>/                   18 slices, e.g. Issues/, Users/, Articles/
            ├── <Group>Client.g.cs     the group's methods on partial YouTrackClient
            ├── <Group>Endpoints.g.cs  the group's nested ApiEndpoints class
            └── <Group>Api.g.cs        the group's members on partial IYouTrackApi
samples/YouTrack.DotNet.Sample/
├── YouTrack.DotNet.Sample.csproj  package reference by default; UseProjectReference builds against src/
├── Program.cs                      entry point; with no arguments it runs the selection written there
├── Cli/                            application, options, settings, client, listing and runner
└── Scenarios/                      61 use cases in 18 folders, plus ISampleScenario and ScenarioBase
tests/YouTrack.DotNet.Tests/        offline xUnit suite for the client
tests/YouTrack.DotNet.Sample.Tests/ the sample scenarios replayed against canned JSON
tools/YouTrack.DotNet.Generator/    the generator (net10.0 console app; YamlDotNet and JsonSchema.Net)
tools/generate_wiki.py              rebuilds the reference pages under docs/wiki/
docs/wiki/                          this documentation
.github/                            CI workflow, issue and pull-request templates, contribution docs
```

## Generated versus hand-written

Only two directories are regenerated: `src/YouTrack.DotNet.Contracts/Models/` and
`src/YouTrack.DotNet/Features/`. Everything else is maintained by hand and survives a regeneration run.

The generated half follows a vertical slice architecture: each resource group is one slice folder
whose operations, route constants and interface members live together. The cross-slice pieces are
the shared kernel — the hand-written HTTP plumbing and the shared model contracts.

| Path | Owner | Notes |
| --- | --- | --- |
| `src/YouTrack.DotNet.Contracts/Models/<Domain>/*.g.cs` | generator | one folder per domain; deleted and rewritten on every run |
| `src/YouTrack.DotNet/Features/Shared/ApiSurface.g.cs` | generator | the partial `ApiEndpoints` and `IYouTrackApi` declarations every slice extends |
| `src/YouTrack.DotNet/Features/<Group>/<Group>Client.g.cs` | generator | the slice's methods on `partial YouTrackClient` |
| `src/YouTrack.DotNet/Features/<Group>/<Group>Endpoints.g.cs` | generator | the slice's nested `ApiEndpoints` class |
| `src/YouTrack.DotNet/Features/<Group>/<Group>Api.g.cs` | generator | the slice's members on `partial IYouTrackApi` |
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
* `BuildUri(relativePath, query, rawQuery)` — appends `?key=value` pairs and percent-encodes both
  sides with `Uri.EscapeDataString`, which is why `$skip` survives as `%24skip` and `$type,id` as
  `%24type%2Cid`; a 3.2 `querystring` value is passed through `rawQuery`.
* `BuildPath(template, values)` — fills the `{name}` placeholders of an `ApiEndpoints` template
  with already-escaped values, in placeholder order.
* `JsonBody<T>` — serializes with the shared options and `application/json`; `FormBody<T>` writes
  `application/x-www-form-urlencoded` from the object's properties.
* `FormQueryString` and `JsonQueryString` — build the raw query for a 3.2 `querystring` parameter.
* `SendAsync<T>` — sends, reads the payload, maps a non-success status to
  `YouTrackApiException`, and deserializes with the shared options. A whitespace-only payload
  yields `default` instead of a JSON error. `SendTextAsync` and `SendBytesAsync` serve text and
  binary responses.
* `Dispose` — disposes the `HttpClient` only when the client created it.

## The generator

`tools/YouTrack.DotNet.Generator` is a plain console app with these files:

| File | Responsibility |
| --- | --- |
| `Program.cs` | parses `generate`, `validate` and `refresh`, applies `--validate`, swaps the staged trees and reports counts |
| `SpecDocument.cs` | reads JSON or YAML, resolving YAML 1.2 core scalars, BOMs and duplicate keys |
| `Spec.cs` | loads the document with `JsonDocument`, follows path-item and parameter refs, flattens paths, all methods and parameter locations, and selects bodies, responses and discriminator maps |
| `MediaTypes.cs` | classifies and ranks JSON, `+json`, wildcard, form, multipart, text and binary representations |
| `SpecSchemaValidator.cs` | evaluates the embedded official schema for the document's 3.0, 3.1 or 3.2 dialect |
| `Schemas/` | the vendored official OpenAPI JSON Schemas, refreshed by `tools/vendor_openapi_schemas.py` |
| `ModelEmitter.cs` | emits one class per schema into `Models/<Domain>/`: type mapping, `allOf` inheritance, discriminator attributes, property de-duplication |
| `ModelDomains.cs` | ordered name map from a schema to its model domain folder, with `Shared` for anything no rule recognizes |
| `OperationPlan.cs` | shared signature plan plus the global method-name assignment used by the client and interface emitters |
| `ApiSurfaceEmitter.cs` | emits `Features/Shared/ApiSurface.g.cs`, the documented partial-type declarations the slices extend |
| `ClientEmitter.cs` | emits one slice: the group's methods on partial `YouTrackClient`, with parameter de-duplication and request/response shapes |
| `ApiEndpointsEmitter.cs` | emits one slice: the group's nested `ApiEndpoints` class with its route constants |
| `InterfaceEmitter.cs` | emits one slice: the group's members on partial `IYouTrackApi`, from the same operation plans as the client |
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
