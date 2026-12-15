# Contributing

Thanks for taking the time to contribute. This repository is a checked-in, generated .NET client,
so the rules below are mostly about keeping generated and hand-written code in step.

## Prerequisites

* .NET SDK 10.0 or later (`dotnet --version`).
* Python 3.12 or later, only for the wiki generator, version check and the retained Kiota scripts.

## Build and test

From the repository root:

```cmd
dotnet build YouTrack.DotNet.slnx -c Release
dotnet test YouTrack.DotNet.slnx --no-build -c Release
python tools/check_version.py
python tools/generate_wiki.py --check
```

The test suite is offline; no YouTrack instance or token is needed. CI also packs both packages in
Release so package validation runs, restores and builds the sample with
`-p:UsePackageReference=true` from that local feed, and runs the corpus sweep, source drift check and
strict MkDocs build. All of these must pass before a pull request is ready.

## Ground rules

1. **Never edit a generated file.** Files under `src/YouTrack.DotNet.Contracts/Models/` and
   `src/YouTrack.DotNet/Features/` carry plain `.cs` names and are deleted and rewritten by the
   generator's CLI, which lives in [IvanMarkitan/CSharpForge](https://github.com/IvanMarkitan/CSharpForge)
   and is reached through `CSHARPFORGE_ROOT`. Change the generator (or the spec) and regenerate
   instead — see [Regenerating](../docs/wiki/Regenerating.md).
2. **Commit generated output with the change.** A generator or spec change must include the
   regenerated tree in the same commit, so the diff shows the actual output change.
3. **Keep the wiki reference pages generated.** After regenerating, run
   `python tools/generate_wiki.py` and commit the result. `--check` is part of CI, so a stale page
   fails the build. Hand-written prose pages are edited directly.
4. **Add a test for behaviour changes.** When generation changes a shape, add a test that pins the
   new URL, body or discriminator instead of trusting that the build is enough.
5. **Do not commit secrets.** Never commit a permanent token, a server URL you do not own, or a
   captured response with real issue content.

## Code style

`.editorconfig` at the repository root defines the conventions: UTF-8, four-space indentation for
C# and Python, two spaces for JSON/YAML/Markdown, file-scoped namespaces and `System` usings first.
Match the style of the surrounding file when in doubt.

## Making a change

1. Fork the repository and create a topic branch.
2. Make the smallest change that solves the problem, with tests.
3. If the spec or generator changed, rerun the generator and the wiki generator.
4. Run `git status --short` and review the diff before committing — an unexpected change usually
   means generated output drifted.
5. Open a pull request and fill in the template.

## Commit messages

Use an imperative subject line that explains why the change is needed, for example
`Keep the wiki in step with regenerated models`. Keep one concern per commit; a spec bump, the
regenerated tree and the wiki refresh belong together, unrelated refactoring does not.

## Release and versioning

The client, the generated projects and the spec are named after the YouTrack version they cover
(`YouTrack_2026.3`). A new YouTrack version gets a new spec file and new generated projects;
existing ones are kept until they are explicitly removed.

The package version lives once in `Directory.Build.props`; raise it there and run
`python tools/check_version.py` to keep `apigen.config.json`, the sample pin and the documentation in
step. Keep `PackageValidationBaselineVersion` one release behind `<Version>` so packing validates
against the last published surface.