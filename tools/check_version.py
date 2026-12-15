#!/usr/bin/env python3
"""Check that the package version agrees across project metadata, config and docs.

The one version lives in ``Directory.Build.props``. This script checks that the two
package projects do not override it and that every place that repeats it — the generator
config, the sample's ``UsePackageReference`` pin, the README release badge and the
documentation install snippets — carries the same number.

    python tools/check_version.py
    python tools/check_version.py --version 0.2.0
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
PROPS_FILE = REPO_ROOT / "Directory.Build.props"


def relative(path: Path) -> str:
    return path.relative_to(REPO_ROOT).as_posix()


def fail(message: str) -> None:
    sys.exit(f"error: {message}")


def find_one(pattern: str, path: Path) -> str:
    text = path.read_text(encoding="utf-8-sig")
    match = re.search(pattern, text)
    if match is None:
        fail(f"{relative(path)}: no match for {pattern!r}")
    return match.group(1)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "--version",
        help="version the caller expects; defaults to the Version in Directory.Build.props",
    )
    arguments = parser.parse_args()

    declared = find_one(r"<Version>\s*([^<\s]+)\s*</Version>", PROPS_FILE)

    for project in sorted((REPO_ROOT / "src").rglob("*.csproj")):
        if re.search(r"<Version>", project.read_text(encoding="utf-8-sig")):
            fail(f"{relative(project)} overrides Version; keep it in Directory.Build.props")

    expected = arguments.version or declared

    checks: list[tuple[str, str]] = [
        (relative(PROPS_FILE), declared),
        (
            "apigen.config.json",
            json.loads((REPO_ROOT / "apigen.config.json").read_text(encoding="utf-8"))["Package"]["Version"],
        ),
        (
            "samples/YouTrack.DotNet.Sample/YouTrack.DotNet.Sample.csproj",
            find_one(
                r'PackageReference Include="YouTrack\.DotNet" Version="([^"]+)"',
                REPO_ROOT / "samples" / "YouTrack.DotNet.Sample" / "YouTrack.DotNet.Sample.csproj",
            ),
        ),
        (
            "README.md release badge",
            find_one(r"release-v([0-9][^-)\s]*)-blue", REPO_ROOT / "README.md"),
        ),
        (
            "README.md release link",
            find_one(r"releases/tag/v([0-9][0-9A-Za-z.\-]*)", REPO_ROOT / "README.md"),
        ),
        (
            "samples/YouTrack.DotNet.Sample/README.md",
            find_one(
                r"consume `YouTrack\.DotNet` ([0-9][0-9A-Za-z.\-]*) from NuGet",
                REPO_ROOT / "samples" / "YouTrack.DotNet.Sample" / "README.md",
            ),
        ),
        (
            "docs/samples/Samples.md",
            find_one(
                r"consume `YouTrack\.DotNet` ([0-9][0-9A-Za-z.\-]*) from NuGet",
                REPO_ROOT / "docs" / "samples" / "Samples.md",
            ),
        ),
        (
            "docs/wiki/Getting-Started.md current version",
            find_one(
                r"`YouTrack\.DotNet` ([0-9][0-9A-Za-z.\-]*) is on nuget\.org",
                REPO_ROOT / "docs" / "wiki" / "Getting-Started.md",
            ),
        ),
        (
            "docs/wiki/Releases.md current version",
            find_one(
                r"`YouTrack\.DotNet` ([0-9][0-9A-Za-z.\-]*) is the current version",
                REPO_ROOT / "docs" / "wiki" / "Releases.md",
            ),
        ),
    ]

    for path in [
        REPO_ROOT / "README.md",
        REPO_ROOT / "docs" / "package-readme.md",
        REPO_ROOT / "docs" / "wiki" / "Getting-Started.md",
        REPO_ROOT / "docs" / "wiki" / "Releases.md",
    ]:
        text = path.read_text(encoding="utf-8-sig")
        versions = re.findall(r"dotnet add package YouTrack\.DotNet --version ([^\s`]+)", text)
        if not versions:
            fail(f"{relative(path)}: no `dotnet add package YouTrack.DotNet --version` line")
        for version in versions:
            checks.append((f"{relative(path)} install command", version))

    regenerating = REPO_ROOT / "docs" / "wiki" / "Regenerating.md"
    checks.append(
        (
            "docs/wiki/Regenerating.md --package-version",
            find_one(r"--package-version\s+([0-9][0-9A-Za-z.\-]*)", regenerating),
        )
    )

    mismatches = [(location, actual) for location, actual in checks if actual != expected]
    if mismatches:
        for location, actual in mismatches:
            print(f"{location}: {actual} (expected {expected})", file=sys.stderr)
        fail(f"{len(mismatches)} version location(s) disagree with {expected}")

    print(f"version {expected} agrees across {len(checks)} locations")


if __name__ == "__main__":
    main()
