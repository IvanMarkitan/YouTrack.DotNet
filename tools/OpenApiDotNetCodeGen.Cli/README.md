# OpenApiDotNetCodeGen.Cli

The command line that produces the checked-in client. It parses arguments, calls the
[library](../OpenApiDotNetCodeGen/README.md), prints what came back and picks an exit code; it holds no
generation logic of its own.

```
usage: OpenApiDotNetCodeGen.Cli <openapi.json|yaml> [sdk-directory] [contracts-directory] [options]
       OpenApiDotNetCodeGen.Cli generate [<openapi.json|yaml>] [sdk-directory] [contracts-directory] [options]
       OpenApiDotNetCodeGen.Cli init [<directory>] [--yes] [options]
       OpenApiDotNetCodeGen.Cli validate <openapi.json|yaml>
       OpenApiDotNetCodeGen.Cli refresh [--url <openapi-url>] [--specs <directory>]
```

A run that does not start with `init`, `validate` or `refresh` is a generation run; `generate` may
also be written out, and then it takes the same positionals and options. Each command answers
`--help` with its own block, so `refresh --help` lists the refresh options and nothing else. The
document may be JSON or YAML, and may be OpenAPI 3.0.x, 3.1.x or 3.2.x.

## Init

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- init.
```

`init [<directory>] [--yes] [options]` asks the project questions and writes `apigen.config.json` into
that folder (default: the working directory). A folder that still holds an older `apigen.json`, or the
earlier `apigen.config`, is read from it, and its answers are written to `apigen.config.json` beside
it. The body is shaped like an
`appsettings.json` and read back with `Microsoft.Extensions.Configuration`, the same way such a file is:
PascalCase sections `Spec`, `Project`, `Namespaces`, `Generation` and `Package`, real booleans, strings,
no secrets:

```json
{
  "$schema": "./apigen.schema.json",
  "Spec": { "Path": "specs/Acme.json" },
  "Project": { "Name": "Catalog", "SplitProjects": false, "Container": true },
  "Namespaces": { "Client": "Catalog", "Contracts": "Catalog.Contracts" },
  "Generation": { "ModelDomains": "prefix", "FallbackModelDomain": "Shared", "FileSuffix": "" },
  "Package": { "Version": "1.0.0", "Author": "Acme" }
}
```

The `$schema` line points at `apigen.schema.json`, which `init` writes beside the answers and which an
editor reads to complete the keys and flag a misspelt one before the run does: the file is a draft
2020-12 schema with `additionalProperties: false` at every level, a pattern for `Project.Name`,
`FallbackModelDomain` and `FileSuffix`, and booleans `SplitProjects` and `Container`.
`Generation.ModelDomains` is an `enum` of `prefix`, `flat` and `beside`; a rule file of your own is
named in `Generation.ModelDomainsFile`, which wins over the policy. Every `Package` key is described
too: `Version`, `Author`, `CopyrightHolder` and the three descriptions must be non-blank, `Url` is an
absolute http or https URL, and an empty `Url`, `Tags`, `Readme` or `Icon` leaves that package property
out. `Package.License` offers `MIT` (the default), `Apache-2.0`, `BSD-3-Clause` and
`GPL-3.0-or-later`, and also accepts any custom SPDX expression such as `MPL-2.0`. A rerun replaces
the schema, since it describes the keys the installed build accepts; the answers themselves are kept.

An answer left blank is not written, so the generator's own default applies, and answering `none`
clears a saved optional answer. A rerun updates the file in place, offering each saved answer as the
default of its question. `--yes`, and a run that gives flags only (`--spec`, `--project-name`,
`--namespace`, `--split-projects`, `--container`, `--model-domains`, `--file-suffix` and the
`--package-*` values),
ask nothing, so an automated call needs no stdin. An interactive run reads the answers back first —
under a `review:` line naming the file: the project and its layout, the namespaces, the document, the
model domains, the file suffix and the package values — and asks `write? (Y/n)`; an `n` writes
nothing, prints `cancelled:` and exits 0. `init --help` names every question and the default it offers.
A document the answers name is opened only to write the model-domain rule file beside it: nothing is
written under `src/`, no generation runs, and no token or credential is asked for.

When a document path is saved, `init` also writes `<platform>.model-domains.json` beside that document
— one `prefix` rule per model folder, the shape a `--model-domains beside` run reads back — unless the
file already exists, in which case it is kept so hand edits survive a rerun. A missing or unreadable
document prints a `warning:` line and the answers are still saved; a saved `--model-domains` that names
a rule file of its own writes no second one. A document path is read from the folder being configured;
when it is given relative to the shell folder instead, `init` finds it there and saves it in the
configured folder's terms, so the later generate run resolves it.

## Generate

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --namespace YouTrack.DotNet --model-domains beside
```

`--url <url>` takes the document from a URL instead of a path, so the download, the patch and the
generation are one run:

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- generate --url https://youtrack.example.com/api/openapi.json --rewrite-host youtrack.example.com --redact-scopes "^perm-|=" --model-domains beside --namespace YouTrack.DotNet
```

The export is downloaded, patched and written to `<working directory>/specs/<platform>_<version>.json`
— the same file `refresh` writes, named the same way — and the run then generates from that file, so
the tree a URL run emits is the one the written document reproduces. `--rewrite-host <host[:port]>` and
`--redact-scopes <regex>` are the two options `refresh` takes for the same job, and both apply to the
copy this run writes. The report names the URL on a `source:` line and the export on an `export:` line
above the `spec:` line the written file gets. A document path and `--url` cannot be given together, and
a configured project whose `apigen.config.json` names a document ignores that path for the URL. A
download that fails, a document the lint rejects, and a run the generator refuses all exit `2`.

The run reads `apigen.config.json` from the folder it writes into — the `--output` folder, the sdk
directory it is given, or the working directory, never a parent — and treats its answers as defaults:
a flag wins over the file, and the file wins over the document or folder derivation. A folder that
still holds an older `apigen.json` or `apigen.config` is read from it when no `apigen.config.json`
sits beside it. Given no
document, the run starts from the file's `"Spec": { "Path": ... }`, resolved against that folder, so a
project configured with `init` regenerates with no arguments. A file that cannot be read, or carries
an unknown key, exits 2 naming it.

The three positionals are the document, the SDK directory and the contracts directory. Give only the
document and the run treats the working directory as the root and writes into `<cwd>/src/<cwd folder
name>Api` — the project `<cwd folder name>` with `<cwd folder name>.Contracts` inside it — so a probe
run in a scratch folder stays in that folder. `--output <folder>` names that root instead, and the
folder's own name is what the container and the projects take: `--output F:\work\Acme` writes
`F:\work\Acme\src\AcmeApi\Acme` and `Acme.Contracts`. `--project-name <name>` supplies that name
instead, so `--output F:\work\Acme --project-name Catalog` writes `F:\work\Acme\src\CatalogApi\Catalog`;
it also works with `--split-projects` and replaces the document's name when such a run is given a root,
while a pair run that gives an sdk directory keeps its folder names and refuses it. Give the SDK
directory alone and the contracts
directory defaults to a folder named after the contracts namespace next to it. A `--split-projects`
run with no SDK directory puts its four dotted projects in that same `<cwd>/src/<cwd folder name>Api`
container; a root given explicitly keeps the document's name instead. `--no-container` drops that
folder, so either layout writes its projects straight into `<cwd>/src`, and the split solution takes
the plain name — `src/Catalog.slnx` beside `src/Catalog.Sdk`.

Nothing about YouTrack is built in: without a naming option the five names come from `info.title`,
so the command above passes `--namespace` only to keep the namespace dotted, and `--model-domains
beside` reads this repository's 19-folder rule file from beside the document. A document titled
`"Stripe REST API"` needs no options at all and writes `StripeClient` and `IStripeApi`.

| Option | What it does |
| --- | --- |
| `--validate` | Check the official OpenAPI JSON Schema before linting. |
| `--namespace <name>` | Namespace of the client and endpoint types (default: `info.title`). |
| `--contracts-namespace <name>` | Namespace of the models (default `<namespace>.Contracts`). |
| `--client <name>` | Emitted client class (default `<Service>Client`). |
| `--interface <name>` | Emitted interface (default `I<Service>Api`). |
| `--service <name>` | Product name in the generated documentation (default: `info.title`). |
| `--model-domains <policy>` | `prefix` (default, the leading word of the type name after any leading version word), `flat` (every model in the fallback folder), `beside` (the rule file beside the document, `<platform>.model-domains.json`), or a JSON rule file. |
| `--fallback-model-domain <folder>` | Folder an unmatched model goes to (default `Shared`). |
| `--write-model-domains [<path>]` | Write the layout the run emitted as a rule file that `--model-domains` reads back; no path writes `<platform>.model-domains.json` beside the document. |
| `--compact-model-domains` | With `--write-model-domains`, write one `prefix` rule per leading name run a folder holds instead of one `exact` rule per model. |
| `--strict-model-domains` | Fail, naming the first ten unmatched models, instead of warning about the fallback. |
| `--json-schema <directory>` | Write every component schema as a draft 2020-12 JSON Schema file under this tree, one per model folder and type name. |
| `--base-url <url>` | Base URL used when the document has none (default `https://<service>.example.com/api/`, which a scaffolding run refuses). |
| `--file-suffix <suffix>` | File-name tail; empty by default, so a slice reads `TagsClient.cs`, and `.g.cs` marks a file as generated. |
| `--scaffold` | Write the csproj pair, their solution and the runtime a tree lacks, keeping what already exists. On by default. |
| `--no-scaffold` | Write only the generated sources, with no csproj, solution or runtime. |
| `--clean` | Delete a stale scaffold or generated file a previous run recorded and this run no longer writes, unless it was edited since; the run records every file it wrote in `<solution>.apigen.manifest.json`. On by default. |
| `--no-clean` | Leave stale files in place; the record is still rewritten, but nothing is deleted. |
| `--resilience` | Chain `AddStandardResilienceHandler` onto the scaffolded DI registration and reference `Microsoft.Extensions.Http.Resilience`; off by default, so a scaffolded package gains no retry, timeout or circuit-breaker dependency. |
| `--buffer-binary` | Read a binary response into a `byte[]` instead of handing back a `Stream`; off by default, so a caller copies a large download as it arrives rather than the client holding the whole body. |
| `--output <directory>` | Root a run with no sdk directory writes into (default: the working directory; the folder's name names the tree unless `--project-name` does). Cannot be given with an sdk directory. |
| `--project-name <name>` | Name of the projects and of the `<name>Api` folder that holds them, with or without `--split-projects` (default: the root folder's name, or the document's for a split run given a root). Refused with a pair run's sdk directory, whose folders already name its projects. |
| `--split-projects` | Treat the sdk directory as a root and write `<name>Api/<name>.Api`, `<name>.Sdk` and `<name>.Contracts`, named after the service; without one the root is the working directory's `src` and the names come from that folder. `--project-name` overrides the name in both cases. |
| `--container` | Write the `<name>Api` folder that holds the projects. On by default. |
| `--no-container` | Write the projects directly in the root, with no `<name>Api` folder above them; a split run's solution then reads `<name>.slnx`. |

### Three projects instead of two

`--split-projects` reads the sdk path as a root, creates a `<name>Api` folder there and writes the
projects inside it with dotted names — the same `info.title` word the client uses, so a run over
`github.json` writes:

```
out\GitHubV3Api\
    GitHubV3Api.slnx       (scaffolded by default, listing the four projects)
    GitHubV3.Api\
    GitHubV3.Sdk\
    GitHubV3.Contracts\
    GitHubV3.Consumer\     (scaffolded by default)
```

Leave the path out and the root is the working directory's `src`, so a bare run writes
`src\<folder name>Api\` with that same shape and takes its names from the working folder — or from the
`--output` folder when one is given — rather than from the service; only an explicit root keeps the
document's name, and `--project-name` wins over all of them.

`--no-container` drops the `<name>Api` level, so that run writes `out\GitHubV3.Api\`,
`out\GitHubV3.Sdk\`, `out\GitHubV3.Contracts\` and `out\GitHubV3.Consumer\` beside each other and
names the solution `out\GitHubV3.slnx`.

| Project | Holds |
| --- | --- |
| `<name>.Api` | `Features/<Group>/<Group>Api.cs` interfaces, `<Group>Endpoints.cs` route constants, `Shared/ApiEndpoints.cs`, `Shared/<Interface>.cs` and `ApiResponse.cs` |
| `<name>.Sdk` | `Features/<Group>/<Group>Client.cs`, the client class, the serializer options and the DI extension |
| `<name>.Contracts` | `Models/<Domain>/` |
| `<name>.Consumer` | a console `Program.cs` that builds the client and prints its type and base address |

`Api` references `Contracts`, `Sdk` references both, and the consumer references `Sdk`, so the
reference graph only ever points one way. Namespaces do not move: `Api` and `Sdk` still declare the
service namespace and `Contracts` still declares `<namespace>.Contracts`, so a consumer's `using`
lines are the same in either layout. The consumer takes its installation from `<SERVICE>_URL` and
`<SERVICE>_TOKEN`, so the placeholder host in the document is never called.

A scaffolded run also writes `<name>Api.slnx` in the container, listing the four projects in dependency
order, so `dotnet build out\GitHubV3Api\GitHubV3Api.slnx` builds the whole tree. Without the split
the solution is named after the sdk project and sits beside it, so the pair here generates
`src\YouTrack.DotNet.slnx` in `src\`.

Without the flag the run writes the two trees it always has, and no contracts directory may be given
with it — the three folder names come from the service, not from an argument.

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- api.json out --scaffold --split-projects
```

### Where a tree puts what it writes

The folder shape is not the one a design brief usually names — a csproj, `Models/`, `Clients/` and
`DependencyInjection/` across the top. A run fills this shape instead, and `--split-projects` moves
the same files into the project that owns them, `Models/` into `.Contracts` and the rest into `.Sdk`
and `.Api`, without renaming anything inside:

| Path | What sits there |
| --- | --- |
| `Models/<Domain>/` | the generated models, one folder per model domain |
| `Features/<Group>/` | the generated group interface, client, route constants and endpoints |
| `Features/Shared/` | the generated `ApiEndpoints.cs` and the client interface |
| `Transport/` | the scaffolded `ApiResponse.cs`, `ApiError.cs` and `<Service>BearerTokenHandler.cs` |
| project root | the scaffolded client class, `<Service>Json.cs`, `<Service>ServiceCollectionExtensions.cs` and the csproj |

Departing from that brief is deliberate:

- There is no `Clients/` folder because a group's client belongs beside its interface, its route
  constants and its endpoints, so one feature is one folder to open and one folder to read. A
  single `Clients/` folder would split every feature across two places.
- There is no `DependencyInjection/` folder because the two files it would hold — the JSON options
  and the `Add<Service>Api` extension — are edited together with the client class they configure,
  and all three sit at the root, where a reader who wants the entry point looks first.
- `Transport/` is a folder of its own because the response envelope, the error type and the bearer
  handler are the part of the tree a run never regenerates. Keeping them out of `Models/` and
  `Features/` keeps the folders a rerun owns apart from the files a hand may edit.

That split is also what makes a rerun safe: it rewrites the generated `Models/` and `Features/`
files and never overwrites a scaffolded file it finds already there, so a change to the envelope,
the handler or the DI extension survives the next run.

The package options apply only to scaffolding, which every run does unless `--no-scaffold` is given.
Every package property is written, and a value left
out becomes a placeholder that makes `dotnet pack` fail until it is replaced, so a generated package
never claims a version, author or license it was not given:

| Option | Default |
| --- | --- |
| `--package-version <version>` | `0.0.0` |
| `--package-author <author>` | `TODO: author` |
| `--package-copyright-holder <name>` | `TODO: copyright holder` |
| `--package-copyright-year <year>` | `2026`, fixed rather than read from the clock |
| `--package-url <url>` | `TODO: project URL` |
| `--package-tags <tags>` | `TODO: package tags` — the contracts package appends `contracts;models` |
| `--package-license <spdx>` | `TODO: license` |
| `--package-description <text>` | `TODO: describe the <project name> package.` |
| `--package-contracts-description <text>` | the same placeholder for the contracts package |
| `--package-api-description <text>` | the same placeholder for the Api package of a `--split-projects` run |
| `--package-readme <path>` | `README.md`, relative to the project |
| `--package-icon <path>` | `icon-128.png`, relative to the project |

Pass `""` for `--package-url`, `--package-tags`, `--package-license`, `--package-readme` or
`--package-icon` to leave that property out of the csproj instead of writing a placeholder.

## Validate

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- validate specs/YouTrack_2026.3.json
```

Prints `schema: conforms to OpenAPI <version>` and `valid: <path> (OpenAPI <version>)` on
conformance, and writes nothing. A finding against the official schema — or a document that cannot
be read — is printed to stderr and exits `2`.

## Refresh

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- refresh --url https://youtrack.example.com/api/openapi.json --rewrite-host youtrack.example.com --redact-scopes "^perm-|="
```

Downloads a raw OpenAPI export, patches it and writes `<specs>/<platform>_<version>.json`, taking the
platform from `info.title` and the version from `info.version`. `--url` falls back to the
`OPENAPI_URL` variable and `--specs` defaults to `specs`. `--rewrite-host <host[:port]>` replaces the
authority of `servers[0].url`, so a checked-in spec stays installation-neutral while a run without it
keeps the export's own host; a relative address, or one carrying user information, is left alone with
a warning. `--redact-scopes <regex>` drops the security scopes it matches, such as a permanent token
an export carries, and without it every scope is kept. The example names both spellings of a token,
`perm:` and `perm-`, because a base64 one carries `=` only when its length needs padding; the scan
reads the same pattern, so a scope the pattern misses is written back and still reported clean.

The patched document is then scanned again, and every problem the scan still finds is printed as a
`FAIL <problem>` line under a `problems:` count. Any problem makes the run exit `1` even though the
file was written, so a spec that still needs attention cannot pass as clean.

## Output and exit codes

In a generation or validate run every label is padded to twelve characters, so every message starts at
the same column. Only the lines with something to say are printed:

```
schema:     conforms to OpenAPI 3.0
spec:       ...\specs\YouTrack_2026.3.json
base url:   https://youtrack.example.com/api/
sdk:        ...\src\YouTrack.DotNet
contracts:  ...\src\YouTrack.DotNet.Contracts
features:   ...\src\YouTrack.DotNet\Features
models:     232
operations: 281
policy:     87 rule(s) in ...\specs\YouTrack.model-domains.json
folders:    19 folder(s), 3 holding one (largest CustomFields, 56)
```

`schema:` appears only with `--validate`, `lint:` only when the document produced a finding, `fixed:`
only when the run repaired or removed something, and `warning:` once per item; a `--url` run adds
`source:` naming the URL it downloaded and `export:` naming the title and version it read, above the
`spec:` line of the file it wrote; `policy:` names what
chose the model folders — `prefix`, `flat`, or the rule file it read — and `folders:` reports how the
folders came out; `schemas:` appears only with `--json-schema` and names the schema tree with its file
count; `domains:` names the rule file `--write-model-domains` wrote;
A scaffolded run adds `scaffold:   wrote n file(s), kept m` and a `solution:` line naming the solution
it wrote or kept, plus `removed:    n stale scaffold file(s)` when `--clean` deleted files the run no
longer writes, and a split run adds `api:` and `consumer:`. `refresh` prints its own block instead —
`refresh:`, `api:` and
`spec:`, `domains:` when a rule file sits beside the new spec, then four counters with longer labels
(`security requirements normalized:`,
`credentials removed:`, `discriminators fixed:`, `$ref siblings wrapped:`), and finally `problems:`
with one indented `FAIL <problem>` line per problem.

`lint:`, `schema:`, `fixed:`, `warning:` and the final counts go to stdout; `failed:`, `error:`,
`aborted:`, `invalid:` and the usage text go to stderr.

Every status line starts with a label in twelve columns. On a terminal the severity words are colored —
red for `error:`, `aborted:` and `invalid:`, yellow for `warning:`, green for `fixed:` — and every other
label stays plain. Output redirected to a file or a pipe, `TERM=dumb` and a set `NO_COLOR` keep all of
it plain, so a log, a CI transcript and a captured test read the bytes they always did.

A failed `refresh` still prints what the run had already computed — the `lint:` line, `fixed:` and every
`warning:` — then `failed: <stage>` and the `refresh failed: …` reason. The stage is one of `download`,
`read`, `patch`, `name`, `write` or `scan`, so a script can tell a dropped connection from a defect in the
generator without reading the message; a write failure names the file it could not replace, which the
exception does not.

| Mode | Exit codes |
| --- | --- |
| generate | `0` on success, `2` for bad arguments, a document error, a lint error, a schema finding or a failed run |
| validate | `0` on conformance, `2` otherwise |
| refresh | `0` when the spec was written and no problem remains, `1` when the download failed or a problem was left, `2` for bad arguments or a lint rejection |

A generation failure prints one `error:` line with the reason — no stack trace — and leaves the
previous tree in place.

## JSON Schema output

`--json-schema <directory>` writes every component schema as its own draft 2020-12 file, in the folder
`--model-domains` chose and under the type name the client uses, so the tree mirrors `Models/`.
The YouTrack document writes 232 files in its 19 folders; Stripe writes 1,987 in its 123.

The files are converted from the OpenAPI dialect, not copied: `nullable: true` becomes a `type` array
carrying `"null"`, a boolean `exclusiveMinimum`/`exclusiveMaximum` becomes numeric, `example` becomes
`examples`, and `discriminator`, `xml` and `externalDocs` are dropped. Everything a draft schema can
carry — `title`, `description`, `format`, `default`, `deprecated`, `readOnly`, `writeOnly` — is kept.

`$ref`s become relative paths between files (`../Customer/Customer.schema.json`), a schema naming
itself is `#`, and a pointer into a component's `$defs` becomes
`Invoice.schema.json#/$defs/Tag` — the `$defs` container stays inside its component, so the fragment
resolves. Pointers inside a vendor extension are rewritten the same way; a pointer no written file
holds is reported as `warning: schema $ref '<pointer>' names no component schema; written as {}.`

The tree is staged and swapped with the others, so a failed run leaves the previous schema tree in
place, and a destination that holds or sits inside the models, features or endpoints tree is refused
before anything is written. Only `components/schemas` is exported: the inline bodies and responses that
raise `models:` above the component count have no name in the document for a `$ref` to reach.

## Examples

Refresh the checked-in spec and regenerate everything:

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- refresh --url https://youtrack.example.com/api/openapi.json --rewrite-host youtrack.example.com --redact-scopes "^perm[-:]|="
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --namespace YouTrack.DotNet --model-domains beside
```

Generate a standalone client from a foreign document, with its own names and project files:

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- api.json out/Acme.Api out/Acme.Api.Contracts --scaffold
```

`info.title` names that client, so no naming option is needed; `--namespace` and the rest override it.

`src/` is generated output: never edit it by hand. Change the document or the generator and regenerate,
then run `python tools/generate_wiki.py` so the reference pages follow. See
[docs/wiki/Regenerating.md](../../docs/wiki/Regenerating.md) for the full procedure.
