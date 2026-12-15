# Releases

Every release ships the same two packages, `YouTrack.DotNet` and `YouTrack.DotNet.Contracts`, in
lockstep: the client depends on the exact Contracts version it was built against. Each release also
has a GitHub release page carrying its notes.

`YouTrack.DotNet` 0.2.0 is the current version. See [Getting started](Getting-Started) for
installation and [API reference](API-Reference) for the surface.

## Version history

| Version | Released | nuget.org | GitHub Packages | Highlights |
| --- | --- | --- | --- | --- |
| 0.2.0 | 2026-12-07 | no | yes | Every generated method returns an `ApiResponse` envelope, and a failed request answers one carrying an `ApiError` instead of throwing. Each method also takes an `Action<HttpRequestMessage>` hook before the cancellation token. The first release that changes the surface: the same 281 operations and 232 models, under new return and parameter shapes. |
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

The current version, from the GitHub Packages feed (register it once, as
[Getting started](Getting-Started) shows):

```cmd
dotnet add package YouTrack.DotNet --version 0.2.0 --source github
```

Any published version can be pinned the same way. Publishing to nuget.org is switched off for now,
so 0.1.6 is the latest version listed there; that one is added without `--source github`:

```cmd
dotnet add package YouTrack.DotNet --version 0.1.6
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

Releases are version-driven and the workflows are manual. Raise `<Version>` in both
`src/YouTrack.DotNet/YouTrack.DotNet.csproj` and `src/YouTrack.DotNet.Contracts/YouTrack.DotNet.Contracts.csproj`,
bump the README release pill and the install snippet on this page and in
[Getting started](Getting-Started), commit, then run the `Release` workflow from the Actions tab and
enter the version without the leading `v`. It runs the three stages in order and stops at the first
failure: `CI` builds, tests and checks the wiki and the site, then `Pages` deploys the site, then
`Publish` builds, tests, packs and pushes both packages to the GitHub Packages feed. `Publish` still
refuses when the version input and the projects' `<Version>` disagree. The `CI`, `Pages` and
`Publish` workflows can also be dispatched on their own, but nothing enforces the order then.
The final stage tags the commit `v<version>` and creates the GitHub release page with generated
notes, so a tag exists only for a release that reached the end. A tag pushed by hand starts no
workflow.

The feed is the only destination for now: `Publish` used to push to nuget.org as well, and that step
is switched off until the 0.2.0 listing there catches up. Each release still packs the symbol
packages beside its nupkgs and keeps them as run artifacts, since the feed does not take them.
