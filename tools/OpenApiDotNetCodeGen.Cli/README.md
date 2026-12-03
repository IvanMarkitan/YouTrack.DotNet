# OpenApiDotNetCodeGen.Cli

The command line that produces the checked-in client. It parses arguments, calls the
[library](../OpenApiDotNetCodeGen/README.md), prints what came back and picks an exit code; it holds no
generation logic of its own.

```
usage: OpenApiDotNetCodeGen.Cli <openapi.json|yaml> [sdk-directory] [contracts-directory] [options]
       OpenApiDotNetCodeGen.Cli validate <openapi.json|yaml>
       OpenApiDotNetCodeGen.Cli refresh [--url <openapi-url>] [--specs <directory>]
```

There is no `generate` verb: a run that does not start with `validate` or `refresh` is a generation
run. The document may be JSON or YAML, and may be OpenAPI 3.0.x, 3.1.x or 3.2.x.

## Generate

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts
```

The three positionals are the document, the SDK directory and the contracts directory. Give only the
document and the run finds the repository root — the nearest ancestor of the working directory that
holds a `.git` entry — and writes into `<root>/src/<root folder name>` with
`<root folder name>.Contracts` beside it. Give the SDK directory alone and the contracts directory
defaults to a folder named after the contracts namespace next to it.

| Option | What it does |
| --- | --- |
| `--validate` | Check the official OpenAPI JSON Schema before linting. |
| `--namespace <name>` | Namespace of the client and endpoint types (default `YouTrack.DotNet`). |
| `--contracts-namespace <name>` | Namespace of the models (default `<namespace>.Contracts`). |
| `--client <name>` | Emitted client class (default `YouTrackClient`). |
| `--interface <name>` | Emitted interface (default `IYouTrackApi`). |
| `--discriminator <name>` | Emitted discriminator attribute (default `YouTrackDiscriminator`). |
| `--service <name>` | Product name in the generated documentation (default `YouTrack`). |
| `--base-url <url>` | Fallback server when the document has none (default `https://youtrack.example.com/api/`). |
| `--file-suffix <suffix>` | File-name tail; empty by default, so a slice reads `TagsClient.cs`, and `.g.cs` marks a file as generated. |
| `--scaffold` | Write the csproj pair and runtime a tree lacks, keeping what already exists. |

The package options apply only to `--scaffold`. Every package property is written, and a value left
out becomes a placeholder that makes `dotnet pack` fail until it is replaced, so a generated package
never claims a version, author or license it was not given:

| Option | Default |
| --- | --- |
| `--package-version <version>` | `0.0.0` |
| `--package-author <author>` | `TODO: author` |
| `--package-copyright-holder <name>` | `TODO: copyright holder` |
| `--package-url <url>` | `TODO: project URL` |
| `--package-tags <tags>` | `TODO: package tags` — the contracts package appends `contracts;models` |
| `--package-license <spdx>` | `TODO: license` |
| `--package-description <text>` | `TODO: describe the <project name> package.` |
| `--package-contracts-description <text>` | the same placeholder for the contracts package |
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
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- refresh --url https://youtrack.example.com/api/openapi.json
```

Downloads a raw YouTrack export, patches it and writes `<specs>/<platform>_<version>.json`, taking the
platform from `info.title` and the version from `info.version`. `--url` falls back to the
`YOUTRACK_URL` variable and `--specs` defaults to `specs`. The export's `servers[0].url` has its host
rewritten to `youtrack.example.com`, so the checked-in spec stays installation-neutral; a relative
address, or one carrying user information, is left alone with a warning.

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
```

`schema:` appears only with `--validate`, `lint:` only when the document produced a finding, `fixed:`
only when the run repaired or removed something, and `warning:` once per item; `--scaffold` adds
`scaffold:   wrote n file(s), kept m`. `refresh` prints its own block instead — `refresh:`, `api:` and
`spec:`, then four counters with longer labels (`security requirements normalized:`,
`credentials removed:`, `discriminators fixed:`, `$ref siblings wrapped:`), and finally `problems:`
with one indented `FAIL <problem>` line per problem.

`lint:`, `schema:`, `fixed:`, `warning:` and the final counts go to stdout; `error:`, `aborted:`,
`invalid:` and the usage text go to stderr.

| Mode | Exit codes |
| --- | --- |
| generate | `0` on success, `2` for bad arguments, a document error, a lint error, a schema finding or a failed run |
| validate | `0` on conformance, `2` otherwise |
| refresh | `0` when the spec was written and no problem remains, `1` when the download failed or a problem was left, `2` for bad arguments or a lint rejection |

A generation failure prints one `error:` line with the reason — no stack trace — and leaves the
previous tree in place.

## Examples

Refresh the checked-in spec and regenerate everything:

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- refresh --url https://youtrack.example.com/api/openapi.json
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts
```

Generate a standalone client from a foreign document, with its own names and project files:

```cmd
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- api.json out/Acme.Api out/Acme.Api.Contracts --namespace Acme.Api --client AcmeClient --interface IAcmeApi --discriminator AcmeDiscriminator --service Acme --scaffold
```

`src/` is generated output: never edit it by hand. Change the document or the generator and regenerate,
then run `python tools/generate_wiki.py` so the reference pages follow. See
[docs/wiki/Regenerating.md](../../docs/wiki/Regenerating.md) for the full procedure.
