#!/usr/bin/env python3
"""Publish a scaffolded client trimmed, and again as native AOT.

The csproj files a scaffold writes turn on ``IsTrimmable`` and ``IsAotCompatible``,
so the only thing that proves the emitted client, its JSON metadata and its
runtime survive the trimmer and the native compiler is a consumer that references
them and is published that way. This script scaffolds a document into a scratch
folder, then publishes the generated consumer app twice — once with
``PublishTrimmed=true`` and once with ``PublishAot=true`` — and fails on any IL2026
or IL3050 warning, the codes that say a reflection-only path would break at run
time inside a trimmed or native build.

    python tools/publish_probe.py                       # the YouTrack document
    python tools/publish_probe.py --document other.json # another document
    python tools/publish_probe.py --keep                # leave the scratch tree

The scratch tree is ``.temp/publish-probe`` and is removed afterwards unless
``--keep`` is given. Native AOT needs a C++ toolchain: Visual Studio with the C++
workload and the Windows SDK on Windows, ``clang`` and ``zlib1g-dev`` on Linux.
"""

from __future__ import annotations

import argparse
import re
import shutil
import subprocess
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_DOCUMENT = REPO_ROOT / "specs" / "YouTrack_2026.3.json"
DEFAULT_ROOT = REPO_ROOT / ".temp" / "publish-probe"
CLI_PROJECT = REPO_ROOT / "tools" / "OpenApiDotNetCodeGen.Cli"
TRIM_CODE_RE = re.compile(r"\b(IL2026|IL3050)\b")
PUBLISHES = (("PublishTrimmed", "-p:PublishTrimmed=true"), ("PublishAot", "-p:PublishAot=true"))


def run(command: list[str]) -> tuple[int, str]:
    """Run a command from the repository root, echoing its output, and return the exit code and text."""
    print(f"+ {' '.join(command)}", flush=True)
    process = subprocess.Popen(
        command,
        cwd=REPO_ROOT,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    assert process.stdout is not None
    lines: list[str] = []
    for line in process.stdout:
        lines.append(line)
        print(line, end="", flush=True)
    return process.wait(), "".join(lines)


def scaffold(document: Path, root: Path) -> Path:
    """Generate the document's split tree into ``root`` and answer the consumer project it wrote."""
    if root.exists():
        shutil.rmtree(root)
    code, _ = run(
        [
            "dotnet",
            "run",
            "--project",
            str(CLI_PROJECT),
            "-c",
            "Release",
            "--",
            "generate",
            str(document),
            "--output",
            str(root),
            "--split-projects",
        ]
    )
    if code != 0:
        sys.exit(f"generate exited {code}; the probe cannot publish a tree it did not write")

    consumers = sorted(root.rglob("*.Consumer.csproj"))
    if len(consumers) != 1:
        sys.exit(f"expected one scaffolded consumer project under {root}, found {len(consumers)}")
    return consumers[0]


def publish(project: Path, name: str, property_flag: str) -> None:
    """Publish the project with one switch on, failing on a trim or AOT warning."""
    code, text = run(
        [
            "dotnet",
            "publish",
            str(project),
            "-c",
            "Release",
            property_flag,
            "-warnaserror:IL2026;IL3050",
        ]
    )
    reported = sorted(set(TRIM_CODE_RE.findall(text)))
    if reported:
        sys.exit(f"{name} reported {', '.join(reported)}; a trimmed or AOT build would break there")
    if code != 0:
        sys.exit(f"{name} exited {code}")
    print(f"{name}: published with no IL2026 or IL3050 diagnostic.", flush=True)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "--document",
        type=Path,
        default=DEFAULT_DOCUMENT,
        help="OpenAPI document to scaffold (default: the checked-in YouTrack export)",
    )
    parser.add_argument(
        "--root",
        type=Path,
        default=DEFAULT_ROOT,
        help="scratch folder the tree is written to (default: .temp/publish-probe)",
    )
    parser.add_argument(
        "--keep",
        action="store_true",
        help="leave the scratch tree in place instead of removing it",
    )
    arguments = parser.parse_args()

    document = arguments.document.resolve()
    root = arguments.root.resolve()
    if not document.is_file():
        sys.exit(f"no document at {document}")

    try:
        project = scaffold(document, root)
        for name, property_flag in PUBLISHES:
            publish(project, name, property_flag)
    finally:
        if not arguments.keep and root.exists():
            shutil.rmtree(root, ignore_errors=True)


if __name__ == "__main__":
    main()