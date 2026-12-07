# OpenApiDotNetCodeGen

The library behind the generator: it reads one OpenAPI document, repairs the shapes it can repair,
lints the rest, plans names and emits a typed .NET client. `src/YouTrack.DotNet` and
`src/YouTrack.DotNet.Contracts` in this repository are its output.

It is console-free and exit-code-free — it returns findings and counts as data and writes nothing but
the generated tree — so the same code drives the
[command line](../OpenApiDotNetCodeGen.Cli/README.md) and the test suite.

## Running it

The usual way is the CLI, which is where the arguments and the output live:

```
dotnet run --project tools/OpenApiDotNetCodeGen.Cli -- specs/YouTrack_2026.3.json src/YouTrack.DotNet src/YouTrack.DotNet.Contracts --namespace YouTrack.DotNet --model-domains beside
```

In code, the whole run is one call:

```csharp
var result = CodeGenerator.Generate(new GenerationOptions
{
    SpecPath = "specs/YouTrack_2026.3.json",
    SdkDirectory = "src/YouTrack.DotNet",
    ContractsDirectory = "src/YouTrack.DotNet.Contracts",
});

if (result.Status != GenerationStatus.Succeeded)
{
    foreach (var finding in result.LintFindings)
    {
        Console.WriteLine($"{finding.Severity}: {finding.Message}");
    }
}
```

The status is `Succeeded` when the run replaces the tree; the other three name why it did not:
`SchemaInvalid` (the document failed the official JSON Schema check), `LintFailed` (a structural
error stopped it before emission) and `Failed` (a load, plan or emission error).

## The run, stage by stage

1. **Read.** `Documents/SpecDocument` accepts JSON or YAML. YAML scalars are resolved with the YAML
   1.2 core schema, so an unquoted `200` is a number and `"200"` a string; an explicit `!!int`,
   `!!float`, `!!bool` or `!!null` tag fixes the type and a value the tag cannot represent is a
   document error rather than a string. Duplicate mapping keys and multi-document streams are
   refused. `Documents/SpecDocumentWriter` renders a document the way `tools/patch_openapi.py`
   serializes it.
2. **Conformance, when asked.** `Documents/SpecSchemaValidator` validates against the schema published
   for the document's own version, using the files embedded from `Schemas/`. Its findings name a
   location such as `#/info/title`.
3. **Import, lint, then repair in memory.** `Documents/SpecReferences` rewrites every `$ref` into
   another file — read from beside the document that writes it — or an `http`/`https` URL, which
   `Documents/RemoteDocument` reads with one GET and the run keeps for every later reference to it.
   The target is copied into the component table its position needs, so lint and the loader see the
   one document a bundle would be. `Authoring/SpecLint` then reports errors, warnings and the fixes it
   applied: errors stop the run, warnings are printed and generation continues, and a 3.1 document
   that still spells nullability as 3.0's `nullable` is repaired. What has no target to import — a
   `$ref` that names nothing, a `urn` or another scheme this run does not read, a Swagger 2.0
   document — is reported instead of rewritten. The compiler-facing build reaches no network, so it
   reports a remote reference rather than following it.
   `Authoring/SpecPatcher` then normalizes a security requirement's shape, adds `$type` to a
   discriminator's `required`, wraps `$ref` siblings in `allOf`, and removes a scope only when the
   caller's redaction pattern names it; these are the repairs `tools/patch_openapi.py` used to write to
   disk, now applied to the in-memory copy so the file on disk is never touched.
4. **Read the API.** `Spec/` turns the document into schemas, operations, parameters — all five
   locations, including 3.2's `querystring` — bodies, media types, responses, the callbacks an
   operation declares, the links a response declares, the base URL a path item or an operation
   names in its own `servers`, and the `example` or `examples` entry a parameter, a media type or a
   schema writes, which `Spec/Examples` resolves through `components.examples` and renders as one
   line of the generated docs.
5. **Plan.** `Planning/OperationPlan` holds everything one operation needs, so the client class and
   the interface are emitted from one description and cannot disagree. `Planning/ParameterGroup`
   decides the one shape that is not a direct argument: an operation with four or more query and
   header parameters carries them in a `public sealed record <Operation>Parameters`, written beside
   the inline request bodies, whose members keep the document's defaults and descriptions.
   `Naming/` assigns the globally
   unique method names, the resource group and route constant for each path, the model domain folder
   and the C# and XML escaping of every name.
6. **Emit.** `Emitting/` writes one vertical slice per resource group: `Features/<Group>/` holds
   `<Group>Client.cs`, `<Group>Api.cs` and `<Group>Endpoints.cs`, `Features/Shared/ApiEndpoints.cs`
   and `Features/Shared/<Interface>.cs` declare the two partial types every slice extends, one
   declaration per file, and the models go to
   `Models/<Domain>/<Name>.cs` under the contracts project, except a model only ever named as a
   request body or only ever named as a response, which goes to `Models/Requests/` or
   `Models/Responses/`. A callback a document declares takes no client method; its route reaches the
   caller as a `public static class <Operation>Callbacks` of `const string` route templates in
   `Models/Requests/`, documented with the payload model read from the body the server sends. A
   response `link` is not part of the body either, so it reaches the caller as a
   `public static class <Operation>Links` of `const string` members in `Models/Responses/`, each
   naming the method it points at and documenting the parameters the follow-up call supplies.
   `GeneratedFile` writes the
   `<auto-generated>` header and only the `using` directives the body actually names, which is why a
   file never carries a namespace it does not use.
7. **Swap.** Emission goes to `Models.tmp` and `Features.tmp`, and `Generation/OutputTree` replaces
   both live trees as one step: a target that cannot be replaced is refused before anything moves, a
   failure after that moves back what had already moved, and a previous tree that cannot be deleted is
   kept and reported as a warning. A failed run therefore leaves the checked-in output intact. With
   `--scaffold`, `Generation/ProjectScaffolder` then adds the csproj pair, the runtime files and the
   package metadata a tree from a foreign spec lacks, keeping any file that already exists.
   `Generation/OutputManifest` records what the pass wrote and what the emitted trees hold in
   `<solution>.apigen.manifest.json`, and a run with `--clean` deletes the recorded files it no longer
   writes while they are unchanged.

## Versions

`Documents/SpecDocument.IsSupportedVersion` accepts 3.0.x, 3.1.x and 3.2.x, and no version is
generated whole. What each still lacks:

* **3.0** — the home ground, and the checked-in document is 3.0.1, but the 3.0 dialect is the one
  without JSON Schema 2020-12: a boolean schema is a lint error naming the position
  (`LintFinding.BooleanSchemaInOpenApi30`), where 3.1 and 3.2 read `true` as raw JSON. Read as
  nothing, in every version: a union (typed `JsonElement`) and a scalar or array root.
* **3.1** — accepted and schema-validated, and the spellings it introduced are read: a `type` array
  including `"null"`, `$defs` wherever it is written, `prefixItems` as a positional record (a JSON
  array on the wire, with `items: false` closing it after the typed positions), `patternProperties`
  as a `Dictionary<string, T>` keyed by the member name, `const` as the fixed value a member is
  initialized to — the type comes from the value when the document names none, and a value no C#
  literal can hold is stated in the remarks — `if`/`then`/`else`, `dependentRequired` and
  `dependentSchemas` as invariants stated on the class, because a member a branch requires stays
  optional when that branch does not apply — `propertyNames` as the rule a map's keys obey,
  `unevaluatedProperties: false` closing an object instead of typing it as a map that would admit
  every key, and `contains` with `minContains`/`maxContains` as a counted rule on the array, while
  `unevaluatedItems: false` closes a `prefixItems` record like `items: false` — and a stray
  `nullable` exchanged for that union (`LintFinding.NullableRewritten`). A `$ref` may also name a
  subschema by the `$anchor` it declares — `#tag` — or by the URI its `$id` declares, with a
  pointer or an anchor after it: `pet`, `pet#`, `pet#/properties/name`; either spelling is typed as
  the class the schema became. The content keywords type the value they describe: a string with
  `contentEncoding: base64` becomes the `byte[]` it decodes to, and one whose `contentMediaType` is
  a binary or unclassified media type — an image, a PDF, `application/octet-stream` — becomes a
  `Stream`, because no serializer writes that content as JSON; JSON, form, multipart and text
  content stay a `string`. A document may also declare the dialect its schemas are written in:
  `jsonSchemaDialect` naming JSON Schema 2020-12 or either OpenAPI base dialect is read silently,
  while any other value is reported once at the document, because every schema is still typed with
  the 2020-12 vocabulary the loader implements. What it still lacks is the rest of JSON Schema
  2020-12 — a numeric `exclusiveMinimum` is not modelled, so a document that leans on it generates
  with a looser type rather than failing. A `webhooks` entry yields no client method — the server
  sends to a URL the caller registers with the provider — but its request body is registered as a
  `<name>Payload` model and a `public interface I<Name>Receiver` beside the request models gives a
  host one typed `Receive` method per delivery.
* **3.2** — the thinnest of the three: the `query` verb, `additionalOperations` and the `querystring`
  parameter reach the emitted client, while an item's `itemSchema` and a tag's hierarchical parent are
  not modelled at all; a webhook is read as 3.1 reads it, as a payload and a receiver.

`CodeGenerator.Validate` proves a document conforms to the official schema for its dialect; it says
nothing about how faithfully the emitted client follows it.

## Folders

| Folder | Contents |
| --- | --- |
| `Authoring/` | `SpecLint` (the checks and the fixes it may apply), `SpecPatcher` (the credential, discriminator and `$ref` repairs) and `LintReport` with `LintFinding`/`LintSeverity` |
| `Documents/` | `SpecDocument` (JSON/YAML reader), `SpecDocumentWriter`, `SpecSchemaValidator`, `SpecReferences` (external `$ref` import), `RemoteDocument` (the one GET a URL costs) and `JsonPointers` |
| `Emitting/` | `ModelEmitter`, `ClientEmitter`, `InterfaceEmitter`, `ApiEndpointsEmitter`, `ApiSurfaceEmitter`, plus `CodeWriter` and `GeneratedFile` |
| `Generation/` | `CodeGenerator` (the entry point), `GenerationOptions`, `CodeGenSettings`, `GenerationResult`, `OutputTree`, `ProjectScaffolder` and `OutputManifest` |
| `Naming/` | `Naming` (identifiers, keywords and XML text), `OperationNaming`, `EndpointNaming`, `SpecIdentity` (the names derived from `info.title`) and `ModelDomainPolicy` (the `flat`/`prefix`/rule-file folder policy) |
| `Planning/` | `OperationPlan`, the shared description of one emitted operation; `ParameterGroup` groups four or more query and header parameters into a `<Operation>Parameters` record; `ModelDirection` puts a request- or response-only root in its own folder ahead of the policy |
| `Refresh/` | `RefreshService` and `RefreshResult` |
| `Schemas/` | The official OpenAPI schemas for 3.0, 3.1 and 3.2 embedded into the assembly; see [its README](Schemas/README.md) |
| `Spec/` | `Spec`/`SpecLoader` and the `SchemaInfo`, `OperationInfo`, `ParameterInfo`, `BodyInfo`, `ResponseInfo` and `PropertyInfo` shapes |

## Public surface

| Type | What it is for |
| --- | --- |
| `CodeGenerator.Generate(GenerationOptions)` | Runs the whole pipeline and returns a `GenerationResult`. |
| `CodeGenerator.Validate(path)` | Checks a document against the official schema and writes nothing. |
| `GenerationOptions` | The paths, the schema check, the names and model-domain policy, the base URL, the file suffix, the scaffold package values, the clean switch and the resilience switch. |
| `GenerationResult`, `GenerationStatus` | The outcome: status, findings, patch counts, warnings, untyped references, base URL and the model and operation counts. |
| `PatchSummary`, `LintFinding`, `SchemaFinding` | The findings the CLI prints, as records. |
| `RefreshService.RefreshAsync(url, specsDirectory, serverHost?, redactScopes?)` | Downloads a raw export, patches it and writes `specs/<platform>_<version>.json`; a host rewrites `servers[0].url` and a pattern removes the security scopes it matches. |

Everything else is internal. `InternalsVisibleTo` grants the CLI and `OpenApiDotNetCodeGen.Tests`
access, which is how the tests reach `SpecLint`, `SpecPatcher` and `OutputTree` directly.

## Guarantees

* **Deterministic.** Operation groups are emitted in ordinal order and no file carries a timestamp or
  a machine path, so an unchanged document and generator produce no `git diff`.
* **Atomic.** The staging trees are swapped as one transaction, with a rollback, so a failure never
  leaves half a client behind.
* **Silent.** The library never writes to the console; the caller decides what to print.
* **Self-describing.** Every emitted file carries `Generated by OpenApiDotNetCodeGen` and no tool
  path, so renaming the tool never rewrites the output.
* **Configurable.** Nothing about a product is built in: the namespace, client, interface,
  discriminator and service name derive from the document's `info.title` unless a `GenerationOptions`
  value overrides them, and the model folders come from the `ModelDomains` policy — `prefix`, `flat`,
  `beside` (the rule file next to the document), or a JSON rule file a product supplies.

## Build and test

```cmd
dotnet build tools/OpenApiDotNetCodeGen/OpenApiDotNetCodeGen.csproj
dotnet test tests/OpenApiDotNetCodeGen.Tests
```

The suite is offline and split by stage: `SpecConformanceTests` and `SpecLoaderTests` for the reader,
`SpecLintTests` and `SpecPatcherTests` for the repairs, `NamingTests` and `GenerationTests` for the
plans and the emitted tree, `OptionsGenerationTests` and `ScaffoldTests` for the configurable names
and the scaffold, `OutputTreeTests` for the swap and `SilenceTests` for the rule that the library
prints nothing.
