# Regenerating

`src/YouTrack.DotNet.Contracts/Models/` and `src/YouTrack.DotNet/Features/` are produced from
`specs/YouTrack_2026.3.json` by `tools/OpenApiDotNetCodeGen.Cli`. Regenerate after the spec
changes, not after a failed build.

## Refreshing the spec

`refresh` downloads a raw export, applies the same three fixes as `tools/patch_openapi.py`
(credential scrub, `$type` added to `required`, `$ref` siblings wrapped in `allOf`) and writes the
result to `specs/<platform>_<version>.json`:

```
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- refresh --url https://youtrack.example.com/api/openapi.json
```

- The URL falls back to the `YOUTRACK_URL` variable; `--specs <directory>` overrides the `specs`
  default.
- The file name combines the first word of `info.title` with `info.version`, so a 2026.3 server
  writes `YouTrack_2026.3.json`.
- `servers[0].url` is rewritten to `https://youtrack.example.com`, keeping the scheme, port and
  path, so the checked-in spec never carries the real installation.
- The export is fetched anonymously, and a UTF-8 BOM is dropped if the server sends one.
- The run prints the patch counters and ends with `problems: 0`; it exits 1 when the document still
  fails a check, and 2 when the lint rejects it before anything is written.
- Refreshing an unchanged server reproduces the committed file byte for byte, so `git status` stays
  empty.

## Command

From the repository root:

```
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts
```

Arguments are `<openapi.json|yaml> <sdk-directory> [contracts-directory]`. The contracts directory
defaults to a sibling folder named after the contracts namespace, which defaults to
`YouTrack.DotNet.Contracts`. The document may be OpenAPI
3.0.x, 3.1.x or 3.2.x and JSON or YAML. The loader reads 3.1 `type` arrays such as
`["string", "null"]` as nullable properties, accepts `$ref` beside other schema keywords, and
follows `$ref`s to `components/parameters`, `requestBodies`, `responses` and `pathItems`.

The 3.2 constructs that change generated code are read too:

- all fixed methods plus `query` and the `additionalOperations` map, sent as written (`COPY`);
- path, query, header, cookie and `querystring` parameters, including `content`-defined parameters
  and `style`/`explode` for query arrays (`form`, `spaceDelimited`, `pipeDelimited`);
- response ranges (`2XX`) and `default`, with exact 2xx codes preferred;
- media type selection, preferring `application/json`, then a `+json` suffix, a wildcard, form data,
  multipart, text and binary. JSON, form, text, binary and multipart bodies are written; text and
  binary responses return `string` and `byte[]`;
- server variables and an absolute `$self`, used to resolve a relative `servers[0].url`.

YAML is read with the YAML 1.2 core schema, so quote string scalars that look like numbers
(`version: "1.0"`); merge keys (`<<`) are not part of 1.2 and are not expanded. Array query
parameters without `explode: false` are sent one entry per value (`?tag=a&tag=b`). The run prints
what it read and wrote:

```
spec:       F:\...\specs\YouTrack_2026.3.json
base url:   https://youtrack.example.com:443/api/
sdk:        F:\...\src\YouTrack.DotNet
contracts:  F:\...\src\YouTrack.DotNet.Contracts
features:   F:\...\src\YouTrack.DotNet\Features
models:     232
operations: 281
```

## Conformance check

Two commands use the official OpenAPI JSON Schema, vendored under
`tools/OpenApiDotNetCodeGen/Schemas/` from spec.openapis.org:

```
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- validate specs/YouTrack_2026.3.json
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --validate
```

`validate` writes nothing and exits 0 when the document conforms, 2 otherwise, printing one line per
failing location such as `#/paths/~1documents: required …`. `--validate` runs the same check before
linting and aborts generation on a finding. The schema is chosen from the document's `openapi`
version: 3.0, 3.1 or 3.2. `tools/vendor_openapi_schemas.py` downloads the three schemas; it converts
the draft-04 3.0 schema to 2020-12 so one validator reads all three.

The check is opt-in because some real-world documents break a MUST while still generating useful
code. Lint remains the default gate, and it now accepts 3.2 and the five parameter locations.

## Naming another API

The defaults emit the YouTrack.DotNet SDK, but every product-specific name is an option, so another
OpenAPI document can produce a differently named client without editing the emitter:

```
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- api.json out/Acme.Api out/Acme.Api.Models --namespace Acme.Api --contracts-namespace Acme.Api.Models --client AcmeClient --interface IAcmeApi --discriminator AcmeDiscriminator --service Acme
```

`--base-url` sets the fallback when the document has no absolute server. `--file-suffix` changes
the marker every generated file carries: it defaults to `.g.cs`, and an empty value
(`--file-suffix ""`) writes plain `.cs` names. Opting out also stops `tools/generate_wiki.py` from
seeing the files, because that tool scans `*.g.cs`. The library exposes the same values on
`GenerationOptions`, plus `ModelDomainSelector` and `FallbackModelDomain` for callers that want a
different model-folder policy. An omitted `--contracts-namespace` derives
`<namespace>.Contracts`, and the contracts directory defaults to a sibling folder of that name.
Generated files carry only `Generated by OpenApiDotNetCodeGen`, so the tool can be renamed without
rewriting them.

## What a run does and does not touch

1. Emits into `Models.tmp/` and `Features.tmp/` beside the targets: one model file per schema in its
   domain folder under `Models/`, and one vertical slice folder per resource group in Features. Each
   slice holds `<Group>Client.g.cs`, `<Group>Endpoints.g.cs` and `<Group>Api.g.cs`;
   `Features/Shared/ApiSurface.g.cs` declares the partial types they extend. The `.g.cs` marker is
   the default `--file-suffix`.
2. Swaps the staging folders in only after every emitter succeeded, replacing `Models/` and
   `Features/`, and removes the leftover `Generated/`. A failure before the swap leaves the previous
   tree untouched and deletes the staging folders.

It leaves alone: `YouTrackClient.cs`, `YouTrackApiException.cs`, `YouTrackDiscriminator.cs`,
`YouTrackServiceCollectionExtensions.cs`, `YouTrackDiscriminatorAttribute.cs`, both `csproj` files,
the solution, the tests and this wiki. Anything you add to a generated file is lost.

## Verify

```
git status --short
dotnet build YouTrack.DotNet.slnx
dotnet test YouTrack.DotNet.slnx
```

Output is deterministic, so on an unchanged spec and unchanged generator `git status` is empty.
A non-empty diff means the spec or the generator changed — review it, do not discard it.

## What the run checks

Before generating, the document is linted and the shapes that can be repaired without guessing are
repaired in memory:

- **Errors** stop the run with exit code 2 and nothing is written: a missing `openapi` version or one
  that is not 3.0.x/3.1.x/3.2.x (Swagger 2.0 included), a `$ref` that does not resolve, two schemas
  that would share one C# type, a boolean schema in a 3.0 document, a parameter with both `content` and
  `schema`, a `querystring` parameter without `content`, a query and a `querystring` parameter on one
  operation, a duplicate `name`/`in` pair, and a `parameters`,
  `responses`, `requestBody`, `content`, media-type or `servers` value that is not the object or array
  it must be. A shape the loader still trips over is reported as
  `error: <spec>: could not be generated: …` with the same exit code instead of a stack trace.
- **Warnings** are printed and generation continues: `oneOf`/`anyOf` or a type union mapping to
  `JsonElement`, a parameter with neither `schema` nor `content`, callbacks and webhooks not becoming
  client operations, path- or operation-level `servers` being replaced by the root server, a
  `deepObject` parameter, a header parameter named `Accept`, `Content-Type` or `Authorization` being
  ignored by the transport,
  a `$ref` that does not name a component schema (an external file or a parameter) being emitted as
  `JsonElement`, and a document without `info`, `paths`, `components.schemas` or an absolute
  `servers[0].url`. The checked-in export reports none.
- **Fixes** are reported as `fixed:` lines: a 3.1 document using `nullable` gets `type: [x, "null"]`,
  and the discriminator, `$ref`-sibling and credential repairs that `refresh` applies are applied here
  too. Generation repairs in memory only; `refresh` writes them, because it owns the file it creates.

The suite exercises the generated surface (URLs, bodies, discriminators), so a build alone is not
enough evidence that a regeneration is sound.

## Refreshing the wiki

The reference pages under `docs/wiki/` mirror `src/YouTrack.DotNet.Contracts/Models/` and
`src/YouTrack.DotNet/Features/`, and `tools/generate_wiki.py` rebuilds them:

```
python tools/generate_wiki.py           # rewrite API-*.md, API-Reference.md, Models.md, _Sidebar.md
python tools/generate_wiki.py --check   # verify only, exit 1 if a page is stale, missing or orphaned
```

Prose pages are never read or rewritten, and an `API-*.md` page whose group no longer exists is
removed. `--check` compares with CRLF normalised, so a working tree converted by git still
verifies clean.

## Changing the output

The generator, not the generated files, is the place to change behaviour:

| Symptom | File to edit |
| --- | --- |
| Wrong C# type for a schema shape | `ModelEmitter.MapType` |
| Wrong model domain folder | `ModelDomains.Resolve` |
| Missing or extra property | `ModelEmitter.WriteProperties` |
| Wrong method name or parameter order | `OperationPlan` / `ClientEmitter` |
| Wrong route constant or missing template | `ApiEndpointsEmitter` / `EndpointNaming` |
| Wrong interface signature | `OperationPlan` / `InterfaceEmitter` |
| Slice folder or file names | `ClientEmitter.Emit`, `ApiEndpointsEmitter.Emit`, `InterfaceEmitter.Emit` |
| Shared partial declarations | `ApiSurfaceEmitter` |
| Wrong `$type` map | `ModelEmitter.DerivedTypes` |
| A lint error, warning or repair | `SpecLint` |
| A media type classified or ranked wrongly | `MediaTypes` |
| A YAML scalar read as the wrong JSON type | `SpecDocument` |
| A conformance finding or schema selection | `SpecSchemaValidator` |
| Request/response plumbing | `YouTrackClient.cs` (hand-written) |

After editing the generator, rerun it and commit both the changed generator and the regenerated
tree together.

## A new spec version

The version belongs in the spec filename and the package version, never in an identifier. To move
to `specs/YouTrack_2027.1.json`, point the generator at it and regenerate the same projects:

```
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2027.1.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts
```

The project, assembly and namespace stay `YouTrack.DotNet`, so consumers keep the same `using`
directives; ship the change under a new package version. If you must keep two versions side by side,
give the new tree a version-free name such as `src/YouTrack.DotNet.Next`; a dotted spec stem is not a
legal C# identifier and would have to be sanitized.

## Do not confuse this with the retained Kiota pipeline

The seven Kiota scripts remain in `tools/` (`sync_client.py`, `patch_openapi.py`,
`ensure_project.py`, `strip_global_prefix.py`, `rename_namespace.py`,
`strip_conditional_compilation.py`, `apply_hiding_modifiers.py`). They were written for the
`YouTrack_2026.3/` Kiota client, which has been removed, so they no longer run end-to-end; they
are kept for reference and for a future Kiota tree. None of their steps apply to `src/YouTrack.DotNet/`
or `src/YouTrack.DotNet.Contracts/`; the active generator is `tools/OpenApiDotNetCodeGen.Cli`, and its
`refresh` mode applies the three patch fixes itself in `SpecPatcher`.