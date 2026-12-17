# YouTrack.DotNet.Contracts

The model package for the [YouTrack.DotNet](../YouTrack.DotNet/README.md) client: the request,
response and transport types generated from the checked-in `YouTrack 2026.3` OpenAPI document.
It targets `net10.0`, has no runtime dependencies beyond the framework, and is referenced by
`YouTrack.DotNet`, so installing the client brings it in automatically.

```cmd
dotnet add package YouTrack.DotNet.Contracts --version 0.2.0
```

## Layout

All types live in the `YouTrack.DotNet.Contracts` namespace and every file is generated, grouped
into domain folders:

| Path | Contents |
| --- | --- |
| `Models/<Domain>/` | 223 generated files across 19 domain folders, e.g. `Issues/`, `Users/`, `Agiles/`, `Projects/` |
| `Models/Requests/` | 11 `<Operation>Parameters` records for operations that take parameters |
| `Models/Responses/` | 9 response-only models |

The models use the serializer's attributes rather than a hand-written mapping: discriminator
metadata drives polymorphism, and the client's generated `YouTrackJsonContext` resolves them
through `System.Text.Json`. See [Polymorphism](../../docs/wiki/Polymorphism.md) and
[Models](../../docs/wiki/Models.md).

Every file is regenerated from the spec. Do not edit a file here by hand — the next generation
replaces it; fix the generator or the spec instead (see [Regenerating](../../docs/wiki/Regenerating.md)).

## Documentation

* [Home](../../docs/wiki/Home.md) — documentation index
* [Models](../../docs/wiki/Models.md) — the model table and naming rules
* [Choosing model folders](../../docs/wiki/Choosing-model-folders.md) — how domains are assigned
* [Repository README](../../README.md) — build, test and regeneration commands
