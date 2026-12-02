# Regenerating

`src/YouTrack.DotNet.Contracts/Models/` and `src/YouTrack.DotNet/Features/` are produced from
`specs/YouTrack_2026.3.json` by `tools/YouTrack.DotNet.Generator`. Regenerate after the spec
changes, not after a failed build.

## Refreshing the spec

`refresh` downloads a raw export, applies the same three fixes as `tools/patch_openapi.py`
(credential scrub, `$type` added to `required`, `$ref` siblings wrapped in `allOf`) and writes the
result to `specs/<platform>_<version>.json`:

```
dotnet run --project tools/YouTrack.DotNet.Generator -- refresh --url https://youtrack.example.com/api/openapi.json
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
dotnet run --project tools/YouTrack.DotNet.Generator -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts
```

Arguments are `<openapi.json> <sdk-directory> [contracts-directory]`. The contracts directory
defaults to a `YouTrack.DotNet.Contracts` sibling of the SDK directory. The document may be OpenAPI
3.0 or 3.1: the loader reads 3.1 `type` arrays such as `["string", "null"]` as nullable properties,
accepts `$ref` beside other schema keywords, and follows `$ref`s to `components/parameters`,
`requestBodies` and `responses`. Array query parameters are sent one entry per value
(`?tag=a&tag=b`). The run prints what it read and wrote:

```
spec:       F:\...\specs\YouTrack_2026.3.json
base url:   https://youtrack.example.com:443/api/
sdk:        F:\...\src\YouTrack.DotNet
contracts:  F:\...\src\YouTrack.DotNet.Contracts
features:   F:\...\src\YouTrack.DotNet\Features
models:     232
operations: 281
```

## What a run does and does not touch

1. Emits into `Models.tmp/` and `Features.tmp/` beside the targets: one model file per schema in its
   domain folder under `Models/`, and one vertical slice folder per resource group in Features. Each
   slice holds `<Group>Client.g.cs`, `<Group>Endpoints.g.cs` and `<Group>Api.g.cs`;
   `Features/Shared/ApiSurface.g.cs` declares the partial types they extend.
2. Swaps the staging folders in only after every emitter succeeded, replacing `Models/` and
   `Features/`, and removes the leftover `Generated/`. A failure before the swap leaves the previous
   tree untouched and deletes the staging folders.

It leaves alone: `YouTrackClient.cs`, `YouTrackApiException.cs`, `YouTrackDiscriminator.cs`,
`YouTrackServiceCollectionExtensions.cs`, `YouTrackDiscriminatorAttribute.cs`, both `csproj` files,
the solution, the tests and this wiki. Anything you add to a `.g.cs` file is lost.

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
  that is not 3.0.x/3.1.x (Swagger 2.0 included), a `$ref` that does not resolve, two schemas that
  would share one C# type, a boolean schema, and a `parameters`, `responses`, `requestBody`, `content`,
  media-type or `servers` value that is not the object or array it must be. A shape the loader still
  trips over is reported as `error: <spec>: could not be generated: …` with the same exit code instead
  of a stack trace.
- **Warnings** are printed and generation continues: `oneOf`/`anyOf` or a type union mapping to
  `JsonElement`, `header`/`cookie` parameters being ignored, a `$ref` that does not name a component
  schema (an external file or a parameter) being emitted as `JsonElement`, and a document without
  `info`, `paths`, `components.schemas` or an absolute `servers[0].url`. The checked-in export reports
  none.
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
| Request/response plumbing | `YouTrackClient.cs` (hand-written) |

After editing the generator, rerun it and commit both the changed generator and the regenerated
tree together.

## A new spec version

The version belongs in the spec filename and the package version, never in an identifier. To move
to `specs/YouTrack_2027.1.json`, point the generator at it and regenerate the same projects:

```
dotnet run --project tools/YouTrack.DotNet.Generator -- specs/YouTrack_2027.1.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts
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
or `src/YouTrack.DotNet.Contracts/`; the active generator is `tools/YouTrack.DotNet.Generator`, and its
`refresh` mode applies the three patch fixes itself in `SpecPatcher`.