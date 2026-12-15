# Releases

Every release ships the same two packages, `YouTrack.DotNet` and `YouTrack.DotNet.Contracts`, in
lockstep: the client depends on the exact Contracts version it was built against. Each release also
has a GitHub release page carrying its notes.

`YouTrack.DotNet` 0.2.0 is the current version. See [Getting started](Getting-Started) for
installation, [Upgrading](Upgrading) for moving from 0.1.x, and [API reference](API-Reference) for
the surface.

## Version history

| Version | Released | nuget.org | GitHub Packages | Highlights |
| --- | --- | --- | --- | --- |
| 0.2.0 | 2026-12-07 | yes | yes | Every generated method returns an `ApiResponse` envelope, and a failed request answers one carrying an `ApiError` instead of throwing. Each method also takes an `Action<HttpRequestMessage>` hook before the cancellation token. The first release that changes the surface: the same 281 operations and 232 models, under new return and parameter shapes. |
| 0.1.6 | 2026-12-02 | yes | yes | The generated client is organized into one vertical slice per resource group under `Features/<Group>/`, and the contract models into domain folders under `Models/<Domain>/`. No public API change: the same 281 operations and 232 models. |
| 0.1.5 | 2026-12-02 | yes | yes | Same code as 0.1.4: released through the new ordered `Release` workflow (CI, Pages, Publish) and ships the updated package readme. No functional changes. |
| 0.1.4 | 2026-12-01 | yes | yes | Same code as 0.1.3: a published version cannot be replaced on the private feed, so it was released again under a new version. No functional changes. |
| 0.1.3 | 2026-12-01 | yes | yes | The packages ship their own Markdown-only readme, so the package page no longer shows the README banner as literal HTML. Publishing to nuget.org moved to Trusted Publishing (OIDC). |
| 0.1.2 | 2026-12-01 | yes | yes | The packages carry the project icon; the repository gained the mark, favicon, banner and social preview. `publish.yml` was introduced, and CI began running on `v*` tags (since made manual). |
| 0.1.1 | 2026-12-01 | no | yes | Maintenance release: warning-free generated surface, strict MkDocs build in CI, Pages deployment, CI runs that cancel superseded pushes. |
| 0.1.0 | 2026-12-01 | no | yes | First release: 281 operations across 18 resource groups, 232 models. |

There are no API changes between 0.1.0 and 0.1.6 — the generated surface is the same 281 operations
and 232 models in every version, and 0.1.6 only moves the generated files into vertical slices and
domain folders, keeping every namespace, type and member name. 0.2.0 is the first release that
changes the surface: every method returns an `ApiResponse` envelope instead of the payload, a
failure is a returned `ApiError` rather than a throw, and a `configureRequest` hook sits between the
last parameter and the cancellation token. 0.1.0 and 0.1.1 predate the move to nuget.org and were
only ever published to the private feed; 0.1.2 was the first public release.

## Installing a specific version

The current version, from nuget.org:

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0
```

Any published version can be pinned the same way. From the private feed, add `--source github` after
registering it (see [Getting started](Getting-Started)):

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0 --source github
```

Versions 0.1.0 and 0.1.1 are available from that feed only.

## Release pages

- [0.2.0](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.2.0) — response envelopes, failures as values, a request hook
- [0.1.6](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.1.6) — vertical slices and domain-grouped models, no API change
- [0.1.5](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.1.5) — same code as 0.1.4, first ordered release
- [0.1.4](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.1.4) — same code as 0.1.3, new version
- [0.1.3](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.1.3) — package readme, Trusted Publishing
- [0.1.2](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.1.2) — package icon, project mark, publish workflow
- [0.1.1](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.1.1) — maintenance
- [0.1.0](https://github.com/IvanMarkitan/YouTrack.DotNet/releases/tag/v0.1.0) — first release

Release pages carry notes only; the packages themselves live in the two registries above, not as
release assets.

## How a release is cut

Releases are version-driven and the workflows are manual. Raise `<Version>` in
`Directory.Build.props` (the shared props file both package projects inherit), keep
`PackageValidationBaselineVersion` one release behind `<Version>` — at 0.2.0 while cutting 0.3.0,
then at 0.3.0 while cutting 0.4.0 — so packing validates the new surface against the last published
one, update `Package.Version` in `apigen.config.json`, bump the sample's `UsePackageReference` pin,
the README release pill and the install snippets in the root README, the package readme, this page
and [Getting started](Getting-Started), then run `python tools/check_version.py` to confirm they
agree. Commit, then run the `Release` workflow from the Actions tab and enter the version without the
leading `v`. It runs the three stages in order and stops at the first failure: `CI` builds, tests,
packs both packages with validation, builds the sample against those packed packages, and checks the
version metadata, the wiki and the site, then `Pages` deploys the site, then `Publish` builds, tests,
packs and pushes both packages to the GitHub Packages feed and to nuget.org.
`Publish` still refuses when the version input and the shared `<Version>` (or any checked version
location) disagree. The `CI`, `Pages` and `Publish` workflows can also be dispatched on their own,
but nothing enforces the order then.
The final stage tags the commit `v<version>` and creates the GitHub release page with generated
notes, so a tag exists only for a release that reached the end. A tag pushed by hand starts no
workflow.

The feed is pushed first and without the symbol packages, which it does not take; each nupkg push to
nuget.org then carries its companion snupkg, so no separate symbol step follows. The nupkgs and
snupkgs are also kept as run artifacts.
