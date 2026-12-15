# Project layout

```
Directory.Build.props               shared package version, build settings and validation baseline
specs/YouTrack_2026.3.json            OpenAPI 3.0.1 document the client is generated from
specs/YouTrack.model-domains.json     87 rules over 19 model folders, read with --model-domains beside
YouTrack.DotNet.slnx                 contracts, client, sample and tests
src/
├── YouTrack.DotNet.apigen.manifest.json  the scaffold record --clean prunes from
├── YouTrack.DotNet.Contracts/
│   ├── YouTrack.DotNet.Contracts.csproj  package identity and metadata; shared settings in Directory.Build.props
│   ├── Models/<Domain>/                223 generated files, grouped by domain
│   ├── Models/Requests/                11 <Operation>Parameters records
│   └── Models/Responses/               9 response-only models
└── YouTrack.DotNet/
    ├── YouTrack.DotNet.csproj         references Contracts and Microsoft.Extensions.*; shared settings in Directory.Build.props
    ├── YouTrackClient.cs              hand-written HTTP plumbing (partial class)
    ├── Transport/ApiResponse.cs       hand-written response envelope
    ├── Transport/ApiError.cs          hand-written failed-response record
    ├── Transport/YouTrackBearerTokenHandler.cs  hand-written handler that sends the permanent token
    ├── YouTrackJson.cs                hand-written serializer options, resolved by the generated context
    ├── YouTrackServiceCollectionExtensions.cs   hand-written AddYouTrackApi registration
    └── Features/                      one vertical slice per resource group
        ├── Shared/ApiEndpoints.cs     the partial ApiEndpoints declaration
        ├── Shared/IYouTrackApi.cs     the partial IYouTrackApi declaration
        ├── Shared/ParameterDefaults.cs  the hoisted long defaults, named after the response and parameter
        ├── Shared/YouTrackJsonContext.cs  the generated serializer context, one entry per model
        └── <Group>/                   18 slices, e.g. Issues/, Users/, Articles/
            ├── <Group>Client.cs       the group's methods on partial YouTrackClient
            ├── <Group>Endpoints.cs    the group's nested ApiEndpoints class
            └── <Group>Api.cs          the group's members on partial IYouTrackApi
samples/YouTrack.DotNet.Sample/
├── YouTrack.DotNet.Sample.csproj  project reference by default; UsePackageReference consumes the package
├── Program.cs                      entry point; with no arguments it runs the selection written there
├── Cli/                            application, options, settings, client, listing and runner
└── Scenarios/                      61 use cases in 18 folders, plus ISampleScenario and ScenarioBase
tests/YouTrack.DotNet.Tests/        offline xUnit suite for the client
tests/YouTrack.DotNet.Sample.Tests/ the sample scenarios replayed against canned JSON
tools/generate_wiki.py              rebuilds the reference pages under docs/wiki/
tools/check_version.py              checks the shared package version across config, sample and docs
docs/wiki/                          this documentation
.github/                            CI workflow, issue and pull-request templates, contribution docs
```

The generator itself is not in this tree. It lives in its own repository,
[IvanMarkitan/CSharpForge](https://github.com/IvanMarkitan/CSharpForge), and the `tools/` scripts
find the checkout through `CSHARPFORGE_ROOT` — falling back to the git-ignored clone at
`tools/CSharpForge`.

## Generated versus hand-written

Only two directories are regenerated: `src/YouTrack.DotNet.Contracts/Models/` and
`src/YouTrack.DotNet/Features/`. Everything else is maintained by hand and survives a regeneration run.

The generated half follows a vertical slice architecture: each resource group is one slice folder
whose operations, route constants and interface members live together. The cross-slice pieces are
the shared kernel — the hand-written HTTP plumbing and the shared model contracts. Every generated
file declares exactly one top-level type, models and runtime alike, so a type is found by its name;
a generic and its non-generic counterpart are one family and share a file, as `ApiResponse` and
`ApiResponse<T>` do.

The generator keeps a record of its own: `<solution>.apigen.manifest.json` beside the solution lists
every scaffold file it owns and every generated file it wrote, each with the SHA-256 of its text with
CRLF folded to LF, so the record reads the same wherever it is checked. A run with
`--clean` deletes the entries it no longer writes while they are unchanged and leaves an edited one
alone.

| Path | Owner | Notes |
| --- | --- | --- |
| `src/YouTrack.DotNet.Contracts/Models/<Domain>/*.cs` | generator | one folder per domain; deleted and rewritten on every run |
| `src/YouTrack.DotNet/Features/Shared/ApiEndpoints.cs` | generator | the partial `ApiEndpoints` declaration every slice extends |
| `src/YouTrack.DotNet/Features/Shared/IYouTrackApi.cs` | generator | the partial `IYouTrackApi` declaration every slice extends |
| `src/YouTrack.DotNet/Features/Shared/ParameterDefaults.cs` | generator | the long parameter defaults the signatures name, one shared class |
| `src/YouTrack.DotNet/Features/Shared/YouTrackJsonContext.cs` | generator | the serializer context: one `[JsonSerializable]` entry per model, plus its list |
| `src/YouTrack.DotNet/Features/<Group>/<Group>Client.cs` | generator | the slice's methods on `partial YouTrackClient` |
| `src/YouTrack.DotNet/Features/<Group>/<Group>Endpoints.cs` | generator | the slice's nested `ApiEndpoints` class |
| `src/YouTrack.DotNet/Features/<Group>/<Group>Api.cs` | generator | the slice's members on `partial IYouTrackApi` |
| `src/YouTrack.DotNet.apigen.manifest.json` | generator | the scaffold record `--clean` reads; rewritten by every scaffolded run |
| `src/YouTrack.DotNet/YouTrackClient.cs` | hand | base URL, bearer header, URI and query building, JSON, failure mapping |
| `src/YouTrack.DotNet/Transport/ApiResponse.cs` | hand | the envelope every method returns |
| `src/YouTrack.DotNet/Transport/ApiError.cs` | hand | status code, request URI, raw body, parsed JSON |
| `src/YouTrack.DotNet/YouTrackJson.cs` | hand | serializer options, including out-of-order discriminator metadata |
| `src/YouTrack.DotNet/YouTrackServiceCollectionExtensions.cs` | hand | `AddYouTrackApi` typed-client registration |
| `Directory.Build.props` | hand | the one `<Version>`, shared build/package metadata, `IsTrimmable`, `IsAotCompatible`, analyzers and the 0.2.0 package-validation baseline |
| `src/YouTrack.DotNet.Contracts/YouTrack.DotNet.Contracts.csproj` | hand | PackageId, description, tags and packed readme/icon; shared properties come from `Directory.Build.props` |
| `src/YouTrack.DotNet/YouTrack.DotNet.csproj` | hand | Contracts and `Microsoft.Extensions.*` references, PackageId, description, tags and packed readme/icon; shared properties come from `Directory.Build.props` |

Both package projects inherit `IsTrimmable` and `IsAotCompatible` from `Directory.Build.props`, so
every build runs the trim, AOT and single-file analyzers over the client and the models instead of
leaving them to the consumer's publish. They also inherit `EnableNETAnalyzers` and
`TreatWarningsAsErrors`, so the SDK's code-quality rules run on every build and a warning fails it
rather than waiting for a reader to notice. The same file sets the shared package metadata,
`EnablePackageValidation` against the published 0.2.0 baseline, and the single `<Version>` read by
`tools/check_version.py`. The scaffold still writes these build properties into a fresh project
pair; the checked-in pair is the author's and keeps them in `Directory.Build.props` so a version
change is one edit.

Never edit a generated `.cs` file: the next generation deletes it. If the output is wrong, fix the
generator (see [Regenerating](Regenerating)).

## What is in the client's hand-written half

* `DefaultBaseUrl` — the installation the spec was exported from.
* One constructor — `YouTrackClient(HttpClient)` — which wraps the `HttpClient` you own.
* `BuildUri(relativePath, query, rawQuery)` — appends `?key=value` pairs and percent-encodes both
  sides with `Uri.EscapeDataString`, which is why `$skip` survives as `%24skip` and `$type,id` as
  `%24type%2Cid`; a 3.2 `querystring` value is passed through `rawQuery`.
* `BuildUriReserved(relativePath, query, names)` — the same, except the named parameters keep the
  RFC 3986 reserved characters literal, for a document that sets `allowReserved`.
* `BuildPath(template, values)` — fills the `{name}` placeholders of an `ApiEndpoints` template
  with already-escaped values, in placeholder order.
* `JsonBody<T>` — serializes with the shared options and `application/json`; `FormBody<T>` writes
  `application/x-www-form-urlencoded` from the object's properties.
* `FormQueryString` and `JsonQueryString` — build the raw query for a 3.2 `querystring` parameter.
* `SendAndReadAsync` — sends, reads the payload and, for a non-success status, builds an
  `ApiError` instead of throwing. The envelope senders wrap its result: `ApiResponse` for a
  bodyless response, `ApiResponse<T>` for one value or a schema-less `JsonElement`,
  `ApiResponse<IReadOnlyList<T>>` for an array, and one sender each for text and bytes. An empty
  payload is an empty list, while a single value that carries no body is a contract violation.
* The class implements no `IDisposable`: it wraps a caller-owned `HttpClient` and owns nothing.

## The generator

The generator lives in [IvanMarkitan/CSharpForge](https://github.com/IvanMarkitan/CSharpForge) as five
trees under `src/`: `CSharpForge.Core` and `CSharpForge.Abstractions` hold the engine, `Providers/`
holds the input front-ends, `Generators/` holds what turns a plan into code, and `Hosts/` holds the
entry points. `Hosts/CSharpForge.Cli` is the command line: it parses `generate`, `init`, `validate`
and `refresh`, prints the findings and chooses the exit code, while
`Hosts/CSharpForge.SourceGenerator` is the incremental source generator that runs a document's
generation during a build.

This SDK drives the OpenAPI front-end, so the folders below are
`src/Providers/CSharpForge.OpenApi/`'s unless the name carries the `Core/` prefix:

| Library folder | Responsibility |
| --- | --- |
| `Documents/` | `SpecDocument` reads JSON or YAML, resolving YAML 1.2 core scalars, BOMs and duplicate keys; `SpecDocumentWriter` renders a document; `SpecSchemaValidator` evaluates the embedded official schema for the document's 3.0, 3.1 or 3.2 dialect; `JsonPointers` resolves local references |
| `Spec/` | the in-memory model: `Spec`, `SchemaInfo`, `PropertyInfo`, `ParameterInfo`, `BodyInfo`, `ResponseInfo` and `OperationInfo`, one type per file; `SpecLoader` flattens paths, all methods and parameter locations and selects bodies, responses and discriminator maps; `MediaTypes` classifies and ranks JSON, `+json`, wildcard, form, multipart, text and binary representations |
| `Authoring/` | `SpecLint` checks a document, `LintReport` collects its findings, and `SpecPatcher` applies the in-memory repairs before modelling |
| `Planning/` | `DocumentPlan` is what every emitter reads — the operations, the schemas, the class each reference is typed as, and the long defaults the document hoists, all settled before a file is written; `SchemaIndex` holds the one resolution rule the loader and the plan share; `OperationPlan` turns one operation into the shared signature plan both the client and interface emitters use, and `ModelPlan`, `ParameterGroup`, `ParameterDefaults`, `SecurityPlan`, `MultipartPlan`, `ModelDirection`, `QueryTyping` and `ResponseTyping` carry the rest of the decisions |
| `Naming/` | `Naming` holds identifier, XML and literal helpers; `EndpointNaming` names routes; `OperationNaming` assigns the global method names; `ModelDomains` maps a schema to its model domain folder, with `Shared` for anything no rule recognizes |
| `Emitting/` | `CodeWriter` handles indentation; every emitter takes a `DocumentPlan` and never the parsed document, so a decision that needs the document is made before the first file is written; `ModelEmitter` emits one class per schema into `Models/<Domain>/` with `allOf` inheritance and discriminator attributes; `ApiSurfaceEmitter` emits `Features/Shared/ApiEndpoints.cs` and the interface file beside it; `ClientEmitter`, `ApiEndpointsEmitter` and `InterfaceEmitter` each emit one slice |
| `Generation/` | the `CodeGenerator` facade, its options and result, and the staging swap that makes a failed run leave the previous tree intact; `GeneratedFileWriter` is the one place a file is opened for writing, so a run's whole output exists as text first and `GenerationResult.Files` hands it back; `CodeGenSettings` carries the namespace, class, service and file names into the emitters |
| `Core/Compatibility/` | the netstandard2.0 shims — collection and string helpers, `IsExternalInit`, `RequiredMembers`, `UnreachableException` — that let the one source tree also compile for the analyzer package |
| `Core/Functional/` | `Option`, `Result`, `Unit` and `CodeGenFailure`, the types the engine's outcomes are carried in |
| `Refresh/` | `RefreshService` downloads an export, lints and patches it, and writes `specs/<platform>_<version>.json` atomically |
| `Validation/` | the vendored official OpenAPI JSON Schemas beside `SpecSchemaValidator`, refreshed by `tools/vendor_openapi_schemas.py` |

The CLI project holds only the entry point: `Program.cs` beside `Parsing/`, `Commands/`, `Output/`
and `Infrastructure/`. The library never writes to the console, so a test can assert on findings and
counts instead of captured output.

The defaults reproduce the YouTrack.DotNet SDK. `GenerationOptions` overrides `Namespace`,
`ContractsNamespace`, `ClientClassName`, `ApiInterfaceName`,
`ServiceName`, `FallbackBaseUrl`, `FallbackModelDomain`, `FileSuffix` and `ModelDomainSelector`; the
CLI exposes all but the last two as `--namespace`, `--contracts-namespace`, `--client`, `--interface`,
`--service`, `--base-url` and `--file-suffix`. `FileSuffix` defaults to empty, so
files keep plain `.cs` names; `.g.cs` marks them as generated and any other extension replaces `.cs`.

Output is deterministic: the same spec produces byte-identical files, so `git diff` after a
regeneration is empty unless the spec or the generator changed. The order is the sort key's, compared
ordinally rather than by culture: models follow the component name as the document spells it and
feature groups follow the Pascal group key, so `Zebra` is written before `apple` while `Apple` comes
before `Mango`, and the order the document lists its paths and schemas in never moves a file.

## One solution

`YouTrack.DotNet.slnx` at the repository root is the only build entry point. It lists the contracts
and client projects under `src/`, the `samples/YouTrack.DotNet.Sample/` sample and the tests under
`tests/`. Use it for `dotnet build` and `dotnet test`; the CI workflow in `.github/workflows/ci.yml`
checks the generator out beside the SDK and runs the same commands on `ubuntu-latest` and
`windows-latest` plus `python tools/sweep_corpus.py`, `python tools/check_src.py`
and `python tools/generate_wiki.py --check`.

`samples/YouTrack.DotNet.Sample/` is the only runnable sample; the Kiota demos that used to live
under `samples/` were deleted with the client. Inside it, `Cli/` holds the command line — options,
settings, the composition root, the listing and the runner — while `Scenarios/` holds the harness
(`ISampleScenario`, `ScenarioBase`, `SampleContext`, `ScenarioCatalog`) beside one folder per
resource group. The project file compiles the sample against `src/`, so a local client change is
exercised before it is released; `-p:UsePackageReference=true` consumes the published
`YouTrack.DotNet` package instead, which is what a consumer installs. `tests/` holds the client suite
and a second project that replays every sample scenario against canned JSON.
