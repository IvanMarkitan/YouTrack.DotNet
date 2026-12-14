# Regenerating

`src/YouTrack.DotNet.Contracts/Models/` and `src/YouTrack.DotNet/Features/` are produced from
`specs/YouTrack_2026.3.json` by the generator's CLI. Regenerate after the spec
changes, not after a failed build.

The generator lives in its own repository,
[IvanMarkitan/CSharpForge](https://github.com/IvanMarkitan/CSharpForge). Point `CSHARPFORGE_ROOT` at
a checkout before running any command below:

```cmd
set CSHARPFORGE_ROOT=C:\src\CSharpForge
```


## Refreshing the spec

`refresh` downloads a raw export, normalizes it in memory and writes the result to
`specs/<platform>_<version>.json`. The repairs are generic — a security requirement's shape, a
discriminator property added to `required`, and `$ref` siblings wrapped in `allOf` — while the two
facts of this installation travel on the command line:

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- refresh --url https://youtrack.example.com/api/openapi.json --rewrite-host youtrack.example.com --redact-scopes "^perm[-:]|="
```

- The URL falls back to the `OPENAPI_URL` variable; `--specs <directory>` overrides the `specs`
  default.
- `--rewrite-host <host[:port]>` replaces the authority of `servers[0].url` so the checked-in spec
  never carries the real installation; without it the export keeps its own host.
- `--redact-scopes <regex>` removes the security scopes it matches, such as the permanent token an
  export can carry, and nothing else: the pattern above names both spellings, `perm:` and `perm-`,
  because a base64 token carries `=` only when its length needs padding. Without a pattern every
  scope is kept, and the scan that follows reads the same pattern, so a scope the pattern misses is
  written back and still reported clean — read `credentials removed:` against the export.
- The file name combines the first word of `info.title` with `info.version`, so a 2026.3 server
  writes `YouTrack_2026.3.json`.
- When a rule file sits beside the destination under the platform name — `YouTrack.model-domains.json`
  here — the run prints `domains:    <path>`, so a refresh names the layout the new version pairs
  with instead of silently starting over.
- The export is fetched anonymously, and a UTF-8 BOM is dropped if the server sends one.
- The run prints the patch counters and ends with `problems: 0`; it exits 1 when the document still
  fails a check, and 2 when the lint rejects it before anything is written.
- Refreshing an unchanged server reproduces the committed file byte for byte, so `git status` stays
  empty.

`generate --url` runs the same download and then generates, patching the export in memory and writing
it to `<working directory>/specs/<platform>_<version>.json` first, so the tree it emits is the one the
written document reproduces. It takes `--rewrite-host` and `--redact-scopes` too, which is what makes
the one-command form below safe to commit:

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- generate --url https://youtrack.example.com/api/openapi.json --rewrite-host youtrack.example.com --redact-scopes "^perm[-:]|=" --namespace YouTrack.DotNet --contracts-namespace YouTrack.DotNet.Contracts --model-domains beside
```

The report adds a `source:` line naming the URL and an `export:` line naming what was downloaded, and
a failed download, a lint rejection or a document the generator refuses exits `2` rather than `1`, so a
generate run still answers `0` or `2` only.

## Init

`init [<directory>] [--yes]` writes the answers a project needs to `apigen.config.json` in that folder
(default: the working directory), in the shape of an `appsettings.json` read back with
`Microsoft.Extensions.Configuration`: PascalCase sections `Spec`, `Project`, `Namespaces`, `Generation`
and `Package`, real booleans, no secrets. A folder that still holds an older `apigen.json`, or the
earlier `apigen.config`, is read from it, and the answers are written to `apigen.config.json` beside
it:

```json
{
  "$schema": "./apigen.schema.json",
  "Project": { "Name": "Catalog", "SplitProjects": false, "Container": true },
  "Namespaces": { "Client": "Catalog", "Contracts": "Catalog.Contracts" }
}
```

The `$schema` line names `apigen.schema.json`, which `init` writes beside the answers: a draft 2020-12
schema over the keys the reader accepts, with `additionalProperties: false` at every level and patterns
for the names and the file suffix, so an editor completes a key or flags a misspelt one before a run
does. `Generation.ModelDomains` is an `enum` of `prefix`, `flat` and `beside`, and a rule file of your
own is named in `Generation.ModelDomainsFile`, which wins over the policy. Every `Package` key is
described too: `Version`, `Author`, `CopyrightHolder` and the three descriptions must be non-blank,
`CopyrightYear` is four digits, `Url` is an absolute http or https URL, and an empty `Url`, `Tags`,
`Readme` or `Icon` leaves that
package property out. `Package.License` offers `MIT` (the default), `Apache-2.0`, `BSD-3-Clause` and
`GPL-3.0-or-later`, and also accepts any custom SPDX expression such as `MPL-2.0`. A rerun replaces the
schema and keeps the answers.

It writes nothing under `src/` and generates no sources, so a project can be configured before its
document exists; a document it names is opened only to write the model-domain rule file beside it —
`<platform>.model-domains.json`, one `prefix` rule per model folder — unless that file already exists,
in which case it is kept and hand edits survive a rerun. A path given relative to the shell folder is
found there and saved in the configured folder's terms, so the later generate run resolves it. A later
generate run in that folder reads the
file as its defaults — an
explicit flag wins, then the file, then the document or folder derivation, and a run given no document
starts from the file's `Spec.Path`, resolved against that folder. A rerun updates it in place, offering
each saved answer as the default of its question, and `--yes` or a run of flags alone asks nothing. A
blank answer is left out of the file, and answering `none` clears a saved optional answer. An
interactive run also reads the answers back under a `review:` line — project and layout, namespaces,
document, model domains, file suffix, package values — and asks `write? (Y/n)`, so an `n` writes
nothing and exits 0. A file that cannot be read, or carries an unknown key, stops a generate run at
exit 2 naming the file.

## Command

From the repository root:

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --namespace YouTrack.DotNet --model-domains beside
```

The repository's own `apigen.config.json` carries those answers, so the shorter `dotnet run --project
%CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli` regenerates the same pair in place: `Project.Container` is false, which
puts the projects in `src` itself rather than a `src/YouTrack.DotNetApi` folder, and
`Generation.ModelDomains` is `beside`, which reads the 87-rule file and keeps the 19 model folders.

`python tools/check_src.py` runs that same bare generate in a scratch folder and compares the tree it
wrote with `src/`, so the checked-in tree is verified to be what the generator writes rather than
assumed to be; CI runs it on every push and names each file that differs, is missing or no longer
matches its recorded manifest hash. A scaffold file the manifest does not record is the author's own,
since the generator never rewrites a file that exists, and is reported rather than failed.

Arguments are `<openapi.json|yaml> [sdk-directory] [contracts-directory]`. Omit the SDK directory and
the run treats the working directory as the root, writing `<working directory>/src/<folder name>Api/`
with the project `<folder name>` and its contracts project `<folder name>.Contracts` inside; a run
started in a scratch folder therefore stays in that folder instead of reaching up to the repository
around it. `--output <folder>` names that root instead of the working directory, and the folder's own
name is what the container and the projects take: `--output F:\work\Acme` writes
`F:\work\Acme/src/AcmeApi/Acme` and `Acme.Contracts`, and cannot be combined with an sdk directory.
`--project-name <name>` picks that name directly — `--project-name Catalog` writes `CatalogApi` with
`Catalog` and `Catalog.Contracts` inside — and it also applies to `--split-projects`, where it replaces
the document's name for a run that is given a root; a pair run with an sdk directory keeps its folder
names and refuses the two together. `--no-container` drops the `<name>Api` level, so either layout
writes its projects straight into `<working directory>/src` — `src/Catalog` and `src/Catalog.Contracts`,
or the four dotted projects and `src/Catalog.slnx` — and the answer is saved as `Project.Container`.

A run that gives no document starts from the `apigen.config.json` in the folder it writes into — the
`--output` folder, the sdk directory it was given, or the working directory, never one of their parents
— and takes the file's answers as defaults for every naming, layout and package value: an explicit flag
wins, then the file, then the derivation above, and the file's `Spec.Path` is read relative to its own
folder. A folder still holding the older `apigen.json` or `apigen.config` is read from it when no
`apigen.config.json` sits beside it. `init` writes that file, so a configured project regenerates with
no arguments; a file that cannot be read, or carries an unknown key, stops the run at exit 2 naming it.

Run from the repository root and the `apigen.config.json` there supplies the answers, so a bare run
targets the checked-in `src/YouTrack.DotNet`; in a folder without that file the project name follows
the folder (`YouTrackApi`), which would scaffold `src/YouTrackApiApi/YouTrackApi`, while the product
names are derived from the document. A `--split-projects` run with no root reads
`<working directory>/src` as its root and puts its `<folder name>.Api` and siblings in that same
`<folder name>Api` container; a root given explicitly keeps the document's name instead. Passing
both paths, as above, is how the checked-in pair is targeted. Run from outside the folders being
replaced: Windows refuses to swap a
directory that is the working directory, and the run then fails with
`could not be generated: The process cannot access the file because it is being used by another process.`

The generator carries no product names. Without `--namespace`, `--client`, `--interface` or
`--service` it derives all four from `info.title`, dropping a version tail and
words such as `API` or `REST`: `"YouTrack REST API"` yields `YouTrack`, `YouTrackClient` and
`IYouTrackApi`, and the spec file name is used when the title is missing.
The checked-in pair is generated with `--namespace YouTrack.DotNet` so the namespace stays dotted.

`--model-domains` picks the model folder. `prefix`, the default, uses the leading word of the type
name (`InvoiceLine` becomes `Models/Invoice/InvoiceLine.cs`); `flat` writes every model to the
fallback folder; `beside` reads the rule file next to the document; and a path names that file
directly. The file holds ordered `exact`, `prefix`, `suffix` and `contains` rules tried against the
C# type name. Beside the document the file is named after the platform — the spec stem without its
`_<version>` tail — so `YouTrack_2026.3.json` pairs with `YouTrack.model-domains.json` and a later
version of the same API reads the same rules. This repository keeps its 19-folder grouping in
`specs/YouTrack.model-domains.json`, so `src/` regenerates byte for byte.

Two folders are decided before that policy. A schema an operation names as its JSON request body,
and names nowhere as a response, is written to `Models/Requests/`; one it names as a response, and
nowhere as a body, to `Models/Responses/`; a schema used both ways keeps its policy folder, because
one class serves both directions and two copies would be free to drift apart. Only the roots move —
a property type is reached from both sides far more often than not. The choice needs no option and
shows up in the report as `9 root model(s) by direction`, which is why this repository's tree
reads 20 folders rather than 19: nine YouTrack schemas are responses only.

Four options complete that policy. `--fallback-model-domain <folder>` names the folder an
unmatched model goes to (`Shared` by default) without editing the rule file, and
`--strict-model-domains` turns that fallback into a failure: the run names the first ten models no
rule matches and writes nothing, so a rule list cannot rot silently. `--write-model-domains
[<path>]` closes the loop the other way — after a successful run it writes the layout the tree
received as a rule file, the shape `--model-domains` reads back, so a grouping can be captured from
a `flat` or `prefix` run and edited from there; with no path it writes beside the document, under
the name `beside` reads. `--compact-model-domains` makes that capture one `prefix` rule per leading
name run a folder holds, plus an `exact` rule wherever a prefix would take a model from its folder:
93 rules instead of 232 for the default YouTrack layout and 126 instead of 3474 for Stripe. The
rules are read from the staged tree before the swap, so a failed write leaves the previous tree in
place, and the run refuses a directory, the document or the very rule file it reads. The run also
reports the policy it used and what the layout came to — `policy:     87 rule(s) in
F:\...\specs\YouTrack.model-domains.json, 9 root model(s) by direction` and `folders:    20
folder(s), 3 holding one (largest CustomFields, 56)` — so a fragmenting default is visible without
opening the tree; see
[Choosing model folders](Choosing-model-folders) for the measured alternatives.

`--json-schema <directory>` writes a second tree: every component schema as its own draft 2020-12
JSON Schema file, in the folder `--model-domains` chose and under the type name the client uses, so
`Models\Issues\Issue.cs` pairs with `Schemas\Issues\Issue.schema.json`. The files are converted rather
than copied — `nullable` becomes a `type` array carrying `"null"`, boolean `exclusiveMinimum` and
`exclusiveMaximum` become numeric, `example` becomes `examples`, and `discriminator`, `xml` and
`externalDocs` are dropped — and a `$ref` becomes a relative path between files, while a pointer into
a component's `$defs` keeps its fragment (`Invoice.schema.json#/$defs/Tag`). The run prints
`schemas:    232 file(s) in <directory>`, and a destination that overlaps the models, features or
endpoints tree is refused. Only components are exported: the inline bodies and responses behind
Stripe's `models: 3474` have no document name a `$ref` could reach, so it writes 1,987 files.

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- specs/StripeRaw.json .temp/stripe/sdk .temp/stripe/contracts --json-schema .temp/stripe/schemas --no-scaffold
```

With an SDK path, the contracts directory defaults to a sibling folder named after the contracts
namespace, which defaults to `<namespace>.Contracts`. The document may be OpenAPI
3.0.x, 3.1.x or 3.2.x and JSON or YAML. The loader reads 3.1 `type` arrays such as
`["string", "null"]` as nullable properties, accepts `$ref` beside other schema keywords, and
follows `$ref`s to `components/parameters`, `requestBodies`, `responses` and `pathItems`. A `const`
pins the member it types: the property is written with a fixed initializer holding the value, a bare
`const` is typed as the kind its value has, and a value no C# literal can spell — a null, an object
or an array — is stated in the member's remarks instead. A conditional applicator is stated on the
class: a member an `if`/`then`/`else` branch requires stays optional in C#, because the branch may not
apply, while `dependentRequired` and a `dependentSchemas` entry become a sentence naming the field
each requires and the field whose presence requires it. A map states what its keys must be — a
`propertyNames` schema becomes one sentence on the member, and a pattern-keyed map the document
closes with `unevaluatedProperties: false` says only a matching key is accepted — while a closed
object with no member of its own is raw JSON rather than a map, which would admit the keys the
document refuses. An array states how many of its elements a `contains` schema demands, counting
`minContains` and `maxContains` as the bounds. A reference may also name a subschema by the
`$anchor` it declares — `#tag` — or by the URI its `$id` declares, with a pointer or an anchor after
it: `pet`, `pet#`, `pet#/properties/name`. Either spelling is typed as the class the schema became,
and a URI the document declares is never read as a file name. The content keywords reach the member
they describe: a string with `contentEncoding: base64` is typed as the `byte[]` it decodes to, and
one whose `contentMediaType` is binary — an image, a PDF, `application/octet-stream` — as a
`Stream`, while JSON, form, multipart and text content stay a `string`. A document may declare the
dialect its schemas are written in: `jsonSchemaDialect` naming JSON Schema 2020-12 or an OpenAPI
base dialect is read silently, while any other value is reported once at the document, since the
loader types every schema with the 2020-12 vocabulary it implements. A `$ref`
that names another file is read too, relative to the document that writes it — the target is
imported beside the components the root document has and the reference becomes local, with the file's
own `#/…` references resolved in that file — so a document split across files generates like one
bundle; a URL is not fetched, and a file reference that names no file fails the run rather than
degrading quietly.

An `example` or `examples` entry written at a parameter, at a media type or at a schema reaches the
generated XML docs as one line, `For example: <c>…</c>`, capped at 240 characters; an `examples`
entry may point at a shared one through `$ref` into `components/examples`, and a parameter that
writes none inherits its schema's. The `--json-schema` export keeps the same keyword in each
draft 2020-12 file.

The 3.2 constructs that change generated code are read too:

- all fixed methods plus `query` and the `additionalOperations` map, sent as written (`COPY`);
- path, query, header, cookie and `querystring` parameters, including `content`-defined parameters
  and `style`/`explode` for query arrays (`form`, `spaceDelimited`, `pipeDelimited`); a scalar
  `default` on a query, header or cookie parameter becomes the C# default the signature can hold
  (`"open"`, `true`, `3`, `-5L`, a number as its text), while an object, an array, an integer out of
  range or a `null` default stays `null`;
- response ranges (`2XX`) and `default`, with exact 2xx codes preferred;
- media type selection, preferring `application/json`, then a `+json` suffix, a wildcard, form data,
  multipart, text and binary. JSON, form, text, binary and multipart bodies are written; a multipart
  body is sent as one part per schema property — a `format: binary` property as a file part under the
  caller's name, a scalar as a text field and a model, map or raw value as a JSON part, optional
  parts included only when supplied. An array of scalars is one part per entry, or one part holding
  the entries comma-joined when the part's `encoding` turns `explode` off, and the encoding's
  `contentType` is the media type the part is written under — a file part's included. A schema
  naming no part keeps the single `files[0]` file part and an empty `properties` map sends an empty
  form, each warned about, as are an array of anything but scalars and an encoding's `style`,
  `headers`, `allowReserved` or wildcard `contentType`; a text response returns `string` and a
  binary one a `Stream`, which the transport hands back unread so a caller copies a large download
  as it arrives — `--buffer-binary` reads it into a `byte[]` instead;
- a media type that declares its entries with `itemSchema` instead of one value: the body is typed
  as the list of one entry — `List<T>` on a client method, `IReadOnlyList<T>` on a callback or a
  webhook receiver — with the entry a model of its own (`PostEventsRequestItem` for an inline body,
  `<Key>PayloadItem` for a callback or a webhook), and the XML docs say how many entries the
  `prefixEncoding` writes together and the media type the `itemEncoding` gives each remaining entry;
  only a JSON representation is written, so a sequence under any other media type is an error;
- server variables, an absolute `$self` used to resolve a relative root `servers[0].url`, and a path
  item's or operation's own `servers` entry — every operation under it sends to that root, and a
  relative entry is resolved against the document base;
- a map (`type: object` with `patternProperties` or `additionalProperties`), typed
  `Dictionary<string, T>` from its value schema at a property, an `items` element, a component root,
  a request body and a response; every pattern naming the same value schema makes one map, and
  patterns that disagree make a map of raw values. A bare `additionalProperties: true`, and a
  free-form `type: object` that names neither a member nor a value schema, are
  `Dictionary<string, JsonElement>`;
- an object written in place — a property, an `items` element, an `allOf` part, a request body or a
  response — as a model named after its owner rather than raw JSON: `Doc.plain` is `DocPlain`, an
  array's element `DocItemsItem`, an inline body `PostThingsRequest` while a body that names a
  schema keeps that schema's name; a `$defs` container is read
  wherever the document writes one, and a `$ref` into it resolves;
- `deprecated: true` on a schema, a property or an operation, written as
  `[Obsolete("Deprecated by the OpenAPI document.")]` on the generated class, property, interface
  method and client method; a property that references a deprecated schema is marked too, and a
  file that names a deprecated model carries `#pragma warning disable CS0618` so the generated tree
  still builds warning-free.

YAML is read with the YAML 1.2 core schema, so quote string scalars that look like numbers
(`version: "1.0"`); merge keys (`<<`) are not part of 1.2 and are not expanded. Array query
parameters without `explode: false` are sent one entry per value (`?tag=a&tag=b`). The run prints
what it read and wrote:

```
spec:       F:\...\specs\YouTrack_2026.3.json
base url:   https://youtrack.example.com:443/api/
sdk:        F:\...\src\YouTrack.DotNet
contracts:  F:\...\src\YouTrack.DotNet.Contracts
solution:   F:\...\YouTrack.DotNet.slnx
features:   F:\...\src\YouTrack.DotNet\Features
models:     232
operations: 281
policy:     87 rule(s) in F:\...\specs\YouTrack.model-domains.json, 9 root model(s) by direction
folders:    20 folder(s), 3 holding one (largest CustomFields, 56)
scaffold:   wrote 0 file(s), kept 9
```

`--write-model-domains [<path>]` adds one line, `domains:    <n> rule(s) in <path>`, naming the rule
file the run wrote; with no path it writes beside the document under the platform name, which is the
file `--model-domains beside` reads. `--compact-model-domains` writes that file as prefix rules, so
`n` counts folders rather than models.

## Conformance check

Two commands use the official OpenAPI JSON Schema, vendored under
`%CSHARPFORGE_ROOT%\src\Providers\CSharpForge.OpenApi\Validation\` from spec.openapis.org:

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- validate specs/YouTrack_2026.3.json
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --validate --namespace YouTrack.DotNet --model-domains beside
```

`validate` writes nothing and exits 0 when the document conforms, 2 otherwise, printing one line per
failing location such as `#/paths/~1documents: required …`. `--validate` runs the same check before
linting and aborts generation on a finding. The schema is chosen from the document's `openapi`
version: 3.0, 3.1 or 3.2. `tools/vendor_openapi_schemas.py` downloads the three schemas; it converts
the draft-04 3.0 schema to 2020-12 so one validator reads all three.

The check is opt-in because some real-world documents break a MUST while still generating useful
code. Lint remains the default gate, and it now accepts 3.2 and the five parameter locations.

## Another API

Nothing about YouTrack is built into the generator. With no naming options, `info.title` names the
tree: a document titled `"Stripe REST API"` writes `namespace Stripe`, `StripeClient`, `IStripeApi`
and `The typed Stripe REST operations`, and its models are grouped by the
leading word of each type name. The spec file name is used when the title is missing.

Every derived name is still an option, so a document can also be renamed as it is generated:

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- api.json out/Acme.Api out/Acme.Api.Models --namespace Acme.Api --contracts-namespace Acme.Api.Models --client AcmeClient --interface IAcmeApi --service Acme
```

`--model-domains` replaces the folder policy: `prefix` (the default) uses the leading word of the
type name, `flat` writes every model to the fallback folder set by `FallbackModelDomain`, `beside`
reads the rule file next to the document, and a path reads one elsewhere — the shape
`specs/YouTrack.model-domains.json` uses:

```json
{ "rules": [ { "prefix": "Invoice", "folder": "Billing" }, { "exact": "PaymentIntent", "folder": "Payments" } ] }
```

`--base-url` supplies the base URL a document without `servers` lacks. Without it the run falls back to
`https://<service>.example.com/api/` — `example.com` is reserved by RFC 2606, so the placeholder never
resolves — and `--scaffold` still refuses, because a placeholder must not ship as a package default.
The base URL is the document's alone: an operation that writes its own `servers` sends there, one that
writes none inherits its path item's, and a relative entry is resolved against the document base the
root entry was resolved against.
`--file-suffix` sets what is appended to every file stem: empty (the default) keeps `<stem>.cs`, `.g.cs`
marks a file as generated, and any other extension replaces `.cs`. `tools/generate_wiki.py` scans `*.cs`, so any other extension
hides the files from it. The library exposes the same values on
`GenerationOptions`, plus `ModelDomains`, `ModelDomainSelector`, `FallbackModelDomain`,
`WriteModelDomains`, `WriteModelDomainsBeside` and `StrictModelDomains` for callers that want a
different model-folder policy. An omitted `--contracts-namespace` derives
`<namespace>.Contracts`, and the contracts directory defaults to a sibling folder of that name.
Generated files carry only `Generated by CSharpForge`, so the tool can be renamed without
rewriting them.

## Security credentials

A document's `security` is a list of alternatives, and a request satisfies any one of them. The
generated client declares the credential of every scheme any alternative names and sends one
alternative per request: `SecurityAlternative` holds its index, zero being the first and the default,
and a value past the last alternative an operation offers sends that last one. Each operation reads
the requirement that applies to it rather than the root alone: an operation that writes its own
`security` decides its own credential, and `security: []` opts out of the root requirement entirely.

An `http` `bearer` scheme needs nothing emitted, and neither does an `oauth2` or `openIdConnect` one,
whose flows describe how a caller obtains the token: the scaffolded client's token constructor
already sets `Authorization: Bearer`. Every other scheme the client can carry becomes a settable
property on the client, declared once in a generated partial at
`Features/Shared/<Client>Security.cs`:

```csharp
public string? HeaderKey { get; set; }   // apiKey in header 'X-Api-Key'
public int SecurityAlternative { get; set; }   // 0 sends the first alternative
```

- an `apiKey` in `header` sets that header on the request, one in `query` adds one more
  `name=value` pair, and one in `cookie` joins the request cookie;
- an `http` `basic` scheme sends the property's `user:password` text as `Authorization: Basic`;
- a scheme only some alternatives name is sent under those: the emitted request guards it with
  `securityAlternative is 1`, so the index really chooses what the request carries.

The index is declared only when an operation offers alternatives that send different schemes; a
document whose alternatives all name the same schemes has nothing to choose, so no knob is emitted.

A `mutualTLS` scheme is not a value a request carries, so the client declares nothing for it: the
scaffolded registration takes an optional `X509Certificate2? clientCertificate` and, when it is given,
sets it as the primary handler's certificate — `ConfigurePrimaryHttpMessageHandler` with
`ClientCertificates = { clientCertificate }` — so a request under the scheme can only be sent by a
client the transport presents that certificate for.

A scheme the client cannot carry is warned about and left to the caller: an `http` scheme other than
`bearer` or `basic`, an `apiKey` without a `name` or outside `header`/`query`/`cookie`, and a
`security` name the document never declares. The checked-in YouTrack document declares one `http`
bearer scheme at the root and overrides it nowhere, so it adds no property and no line to the
generated tree.

## Scaffolding a new project pair

A generate run writes the generated sources and, by default, the files a fresh pair needs — only the
ones that are missing: both `csproj` files with their package block, `<Client>.cs`,
`Transport/ApiResponse.cs`, `Transport/ApiError.cs`, `Transport/YouTrackBearerTokenHandler.cs`,
`<Service>Json.cs`, `<Service>ServiceCollectionExtensions.cs` and the solution that lists the
projects — nine files in all, twelve when the run also splits the pair into three projects and
writes their consumer.
`--no-scaffold` writes the generated sources alone, and `--scaffold` remains accepted as the default.

The DI extension registers the typed client with its base address and bearer token. `--resilience`
also chains the standard resilience handler onto that registration and adds
`Microsoft.Extensions.Http.Resilience` to the sdk project, so the client retries a transient failure,
times it out and trips a circuit breaker with the handler's defaults. The switch is off by default,
which is why the checked-in pair references only `Microsoft.Extensions.Http`.

`--buffer-binary` changes what a binary response returns instead of how the client is registered. A
scaffolded client hands a binary body back as a `Stream` — the transport reads with
`ResponseHeadersRead`, so a large download reaches the caller as it arrives and the stream closes the
response beneath it when it is disposed. The switch turns that into a `byte[]`, read in full before
the method returns, which suits a small payload a caller wants to hash or keep. It is off by default,
so a run over a document with an `application/octet-stream`, image or PDF response emits
`ApiResponse<Stream>`; the scaffold's client template carries only the helper the run chose, since the
other would answer a type no method in the client returns.

The solution sits beside the sdk folder and is named after the sdk project, so this repository's pair
generates `src/YouTrack.DotNet.slnx`; a split run writes `<name>Api.slnx` inside the `<name>Api`
container instead. It lists every project the pass wrote, relative to its own folder and with forward
slashes, in dependency order — contracts, interfaces, client, consumer — so
`dotnet build src/YouTrack.DotNet.slnx` builds the pair and
`dotnet build out/GitHubV3Api/GitHubV3Api.slnx` builds the whole split tree. Like the rest of the
scaffold it is written once and kept after that, so hand edits to it survive a regeneration.

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- api.json out/Acme.Api out/Acme.Api.Models --namespace Acme.Api --contracts-namespace Acme.Api.Models --client AcmeClient --interface IAcmeApi --service Acme --package-tags acme --scaffold
```

The run ends with `scaffold:   wrote 9 file(s), kept 0`; an identical second run prints
`wrote 0 file(s), kept 9` and leaves the files alone, so hand edits and a later version bump
survive. The `solution:` line names the file either way.

### The output record and what a run cleans

A scaffolded run writes `<solution>.apigen.manifest.json` beside the solution —
`src/YouTrack.DotNet.apigen.manifest.json` here — with two arrays, each entry a path and the SHA-256
of its text with CRLF folded to LF, so a tree generated or checked on a platform that stores LF
records the same hashes:

- `scaffold` — the project files the run owns. A file written once and then kept, so a file the
  generator stops producing would otherwise stay forever.
- `generated` — every file the emitted trees hold after the swap: the models, the feature slices, the
  Api project's features and, when `--json-schema` ran, the schema tree. It is a record of what the
  run wrote, not an ownership claim.

Entries are relative to the manifest with forward slashes, sorted ordinal so the order does not depend
on the platform's own path comparison; the file is two-space indented, CRLF and BOM-free, so a second
run over an unchanged tree leaves it byte-identical. A file this run
keeps because it already exists enters `scaffold` too when its bytes are exactly what the scaffold
would have written, so the checked-in pair is covered without a first run having to rewrite anything.

`--clean` (the default) deletes a recorded path the run no longer writes, as long as its bytes still
match; a file that changed since is the author's, so it is kept and reported. For the scaffold that
is a runtime file a newer generator dropped; for the generated half it is the case the swap cannot
reach, such as a json-schema tree a later run stops asking for:

```
removed:    1 stale scaffold file(s)
removed:    2 stale generated file(s)
warning:    stale generated file 'schemas/Doc/Doc.schema.json' was edited and is left alone.
```

`--no-clean` deletes nothing but still rewrites the record, keeping the stale entries it could not
remove so a later clean run can. A missing manifest means nothing to prune; an unreadable one is
reported, treated as empty and replaced. A version 1 manifest, which held one `files` array, is read
as the scaffold half.

Every package property is written, and every value the author does not supply is a
placeholder, so a scaffolded pair has the same shape as the checked-in one without claiming a
version, author or product it was not given: `Version` is `0.0.0`, `Authors` is `TODO: author`, the
copyright line reads `Copyright (c) 2026 TODO: copyright holder`, each description is
`TODO: describe the <project name> package.`, the tags are `TODO: package tags`, the license is
`TODO: license`, the project and repository URLs are `TODO: project URL` with `RepositoryType` `git`,
and the packed readme and icon are `README.md` and `icon-128.png` beside the csproj. The copyright
year is a fixed default rather than the clock's, so two runs a year apart write the same bytes;
`--package-copyright-year` or `Package.CopyrightYear` pins another. The pair still
builds, but `dotnet pack` stops at `NU5032` for the placeholder license and `NU5019` for the readme
and icon files it cannot find, so a packaged release waits until the author fills those in. The
`--package-*` options fill them in; supplied tags gain `rest;api;httpclient` or `contracts;models`,
and an empty value leaves its property out entirely.

Passing the values `src/` carries makes the scaffolded pair byte for byte the checked-in one; the
runtime files need no option and come out identical either way:

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --scaffold --namespace YouTrack.DotNet --model-domains beside --package-version 0.2.0 --package-author IvanMarkitan --package-copyright-holder "Ivan Markitan" --package-url https://github.com/IvanMarkitan/YouTrack.DotNet --package-tags "youtrack;jetbrains" --package-license MIT --package-readme "..\..\docs\package-readme.md" --package-icon "..\..\docs\wiki\assets\icon-128.png" --package-description "Typed .NET client for the YouTrack REST API, generated from the YouTrack 2026.3 OpenAPI document." --package-contracts-description "Request and response models for the YouTrack.DotNet client, generated from the YouTrack 2026.3 OpenAPI document."
```

The scaffold step runs after the tree swap, so a run that fails to generate writes nothing.

### Three projects instead of two

`--split-projects` reads the sdk argument as a root, creates a `<name>Api` folder there and writes the
projects inside it with dotted names — the same word `info.title` gives the client, or the one
`--project-name` supplies — so a run over `github.json` writes:

```
out\GitHubV3Api\
    GitHubV3Api.slnx       (scaffolded by default, listing the four projects)
    GitHubV3.Api\
    GitHubV3.Sdk\
    GitHubV3.Contracts\
    GitHubV3.Consumer\     (scaffolded by default)
```

```cmd
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- api.json out --scaffold --split-projects
```

| Project | Holds |
| --- | --- |
| `<name>.Api` | the `<Group>Api.cs` interfaces, `<Group>Endpoints.cs` route constants, `Shared/ApiEndpoints.cs`, `Shared/<Interface>.cs` and `Transport/ApiResponse.cs` |
| `<name>.Sdk` | the `<Group>Client.cs` slices, the client class, the serializer options and the DI extension |
| `<name>.Contracts` | `Models/<Domain>/`, `Models/Requests/` and `Models/Responses/` |
| `<name>.Consumer` | a console `Program.cs` that builds the client from `<SERVICE>_URL` and `<SERVICE>_TOKEN` |

`Api` references `Contracts`, `Sdk` references both and the consumer references `Sdk`, so the arrow
never points back at the client. Namespaces stay where they are — `Api` and `Sdk` declare the service
namespace, `Contracts` declares `<namespace>.Contracts` — so a consumer's `using` lines do not change
between the two layouts. No contracts directory may be passed with the flag, and the folder names
come from the service rather than an argument, so omitting the root puts the container in the
repository's `src` — the folder a bare pair run writes into — and the same run reads
`src\GitHubV3Api\`. The checked-in pair here is generated without it.

## What a run does and does not touch

1. Emits into `Models.tmp/` and `Features.tmp/` beside the targets: one model file per schema in its
   domain folder under `Models/`, or in `Requests` or `Responses` when only one direction names it,
   plus one `Requests/<Operation>Parameters.cs` record for an operation that carries four or more
   query and header parameters, one `Requests/<Operation>Callbacks.cs` class for an operation that
   declares a callback — a `const string` per runtime expression the server delivers that callback
   to, its doc comment naming the payload model read from the body the server sends — one
   `Responses/<Operation>Links.cs` class for a response that declares a link — a `const string` per
   link naming the method it points at, its doc comment naming the operation and the parameters the
   follow-up call supplies — and one
   vertical slice folder per resource group in Features. Each
   slice holds `<Group>Client.cs`, `<Group>Endpoints.cs` and `<Group>Api.cs`;
   `Features/Shared/ApiEndpoints.cs` and `Features/Shared/IYouTrackApi.cs` declare the partial types
   they extend, `Features/Shared/ParameterDefaults.cs` holds the long parameter defaults a signature
   names, one declaration per file — a grouped operation's defaults sit on its record instead. Files
   carry no marker
   unless `--file-suffix` gives one. A slice is named after the operation's first `tags` entry;
   without one, after the first path segment that names a resource, skipping leading `v1`, `v2`,
   `v1.0`, `api` and `rest` segments — `/api/v1/pets` lands in `Pets` — while a path that opens with
   a template lands in `Root`. The checked-in export declares no tags and no version segment, so it
   groups exactly as before. A slice's `Base` carries the version and container segments along with
   the resource segment — `/v1/customers` reads `Base = "v1/customers"` — so each constant names only
   the rest of its path, and a route spelled against another version, such as `/v2/billing/...`,
   stands alone as an absolute template beside it.
2. Swaps the staging folders in only after every emitter succeeded, replacing `Models/` and
   `Features/` — and, in a split run, the Api project's `Features/` as a third tree in the same
   step — and removes the leftover `Generated/`. A failure before the swap leaves the previous
   tree untouched and deletes the staging folders.

It leaves alone: `YouTrackClient.cs`, `Transport/ApiResponse.cs`, `Transport/ApiError.cs`,
`YouTrackJson.cs`, `YouTrackServiceCollectionExtensions.cs`, both `csproj` files,
`src/YouTrack.DotNet.slnx` once it exists, the repository's own root solution, the tests and this
wiki. Anything you add to a generated file is lost. `Features/Shared/YouTrackJsonContext.cs` is
generated, so it is swapped with the rest of `Features/`: add a model and the next run lists it.
With `--scaffold` those files are written instead of left alone, and only where none exist; a
context lists every model, so the settings and the client keep compiling together.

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
  `schema`, an `itemSchema` that is not a schema object, a request body declaring `itemSchema` under a
  media type that is not JSON, a `querystring` parameter without `content`, a query and a `querystring`
  parameter on one
  operation, a duplicate `name`/`in` pair, and a `parameters`,
  `responses`, `requestBody`, `content`, media-type or `servers` value that is not the object or array
  it must be, a response `headers`, `links` or link `parameters` value that is not an object, a link
  that is not an object, and a link that names neither `operationId` nor `operationRef`. A shape the
  loader still
  trips over is reported as
  `error: <spec>: could not be generated: …` with the same exit code instead of a stack trace.
  A component name is PascalCased exactly as the document spells it, so `issue` and `Issue` are the one
  type `Issue`: the run names both and stops rather than emitting one of them. Neither is renamed,
  because a suffix would leave a `$ref` pointing at a type the document never writes; the numeric
  suffix is only for a model the generator synthesizes itself, such as an inline object or a `$defs`
  member, and it is chosen so a component of that name keeps its own.
- **Warnings** are printed and generation continues: a `oneOf`/`anyOf` or type union that no single
  discriminated base can carry, and so maps to `JsonElement` (the members of one that are all
  references into such a hierarchy are typed as that base), a parameter with neither `schema` nor
  `content`, the
  `headers` of a status the method does not select, a `false` schema in a 3.1 or 3.2 document, which
  accepts no value and leaves no C# type that could express that, a `deepObject` parameter, a header
  parameter named `Accept`, `Content-Type` or `Authorization` being ignored by the transport,
  a security scheme the client cannot carry, a `security` name the document never declares,
  a `$ref` that does not name a component schema or a `$defs` member of one (a URL, a parameter, a
  pointer the document never writes) becoming `JsonElement` in a type
  position and dropping the parameter, request body, response or path item it stands for — a
  `$ref` to another file is not one of these: it is read and imported first, so it is resolved as
  the local reference it becomes — and
  a document without `info`, `paths`, `components.schemas` or an absolute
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
| Wrong model domain folder | `specs/YouTrack.model-domains.json`, or the `--model-domains` policy |
| Missing or extra property | `ModelEmitter.WriteProperties` |
| Wrong method name or parameter order | `OperationPlan` / `ClientEmitter` |
| Wrong route constant or missing template | `ApiEndpointsEmitter` / `EndpointNaming` |
| Wrong interface signature | `OperationPlan` / `InterfaceEmitter` |
| Slice folder or file names | `ClientEmitter.Emit`, `ApiEndpointsEmitter.Emit`, `InterfaceEmitter.Emit` |
| Which feature group a route lands in | `EndpointNaming.Group` |
| Shared partial declarations | `ApiSurfaceEmitter` |
| Wrong `$type` map | `ModelEmitter.DerivedTypes` |
| A lint error, warning or repair | `SpecLint` |
| A security credential not sent, or a warning about one | `SecurityPlan` / `ClientEmitter` |
| A media type classified or ranked wrongly | `MediaTypes` |
| A YAML scalar read as the wrong JSON type | `SpecDocument` |
| A conformance finding or schema selection | `SpecSchemaValidator` |
| Request/response plumbing | `YouTrackClient.cs` (hand-written) |
| Scaffolded csproj and runtime | `Generation/ProjectScaffolder.cs` |

After editing the generator, rerun it and commit both the changed generator and the regenerated
tree together.

## A new spec version

The version belongs in the spec filename and the package version, never in an identifier. To move
to `specs/YouTrack_2027.1.json`, point the generator at it and regenerate the same projects:

```
dotnet run --project %CSHARPFORGE_ROOT%\src\Hosts\CSharpForge.Cli -- specs/YouTrack_2027.1.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts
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
or `src/YouTrack.DotNet.Contracts/`; the active generator is the `CSharpForge.Cli` in its own
repository, and its `refresh` mode applies the three patch fixes itself in `SpecPatcher`.