#!/usr/bin/env python3
"""Generate, build and count every OpenAPI document under ``specs/``.

The 2026-12-02 and 2026-12-04 corpus sweeps were run by hand, one document at a
time, so nothing caught a regression on a document nobody re-ran. This script is
that sweep as one command: for each document it scaffolds a split tree into a
scratch folder, reads the model, operation and warning counts the generator
printed, builds the tree — which compiles the client, its models and the consumer
app — and answers one row per document. Any failed generate or build exits 1, so
CI red means the corpus red.

    python tools/sweep_corpus.py                 # every document under specs/
    python tools/sweep_corpus.py specs/other.json  # just these documents
    python tools/sweep_corpus.py --keep          # leave the scratch trees in place

A file counts as a document when it is ``.json`` whose top level states an
``openapi`` version, or when it is ``.yaml``/``.yml``; a ``*.model-domains.json``
rule file and an exported schema never match. The scratch trees live in
``.temp/corpus-sweep`` and are removed afterwards unless ``--keep`` is given.
"""

from __future__ import annotations

import argparse
import json
import re
import shutil
import subprocess
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_SPECS = REPO_ROOT / "specs"
DEFAULT_ROOT = REPO_ROOT / ".temp" / "corpus-sweep"
CLI_PROJECT = REPO_ROOT / "tools" / "OpenApiDotNetCodeGen.Cli"
MODELS_RE = re.compile(r"^models:\s+(\d+)$", re.MULTILINE)
OPERATIONS_RE = re.compile(r"^operations:\s+(\d+)$", re.MULTILINE)
WARNING_RE = re.compile(r"^warning:", re.MULTILINE)


def run(command: list[str]) -> tuple[int, str]:
    """Run a command from the repository root and return the exit code and its output."""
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
    text = process.stdout.read()
    return process.wait(), text


def documents(paths: list[Path]) -> list[Path]:
    """Filter the given paths down to the OpenAPI documents the sweep generates."""
    found: list[Path] = []
    for path in sorted(paths):
        if not path.is_file() or path.name.endswith(".model-domains.json"):
            continue
        if path.suffix in {".yaml", ".yml"}:
            found.append(path)
            continue
        if path.suffix != ".json":
            continue
        try:
            data = json.loads(path.read_text(encoding="utf-8-sig"))
        except (ValueError, OSError):
            continue
        if isinstance(data, dict) and "openapi" in data:
            found.append(path)
    return found


def project_name(path: Path) -> str:
    """A project name the file name can carry: letters and digits, so no dot reaches a csproj."""
    name = re.sub(r"[^A-Za-z0-9]", "", path.stem)
    return name or "Probe"


def count(pattern: re.Pattern[str], text: str) -> int:
    """The single number a generator status line prints, or zero when the line is absent."""
    match = pattern.search(text)
    return int(match.group(1)) if match else 0


def build(tree: Path) -> tuple[bool, str]:
    """Build the solution a scaffolded tree holds, answering whether it compiled and the output."""
    solutions = sorted(tree.rglob("*.slnx"))
    if len(solutions) != 1:
        return False, f"expected one solution under {tree}, found {len(solutions)}"
    code, text = run(["dotnet", "build", str(solutions[0]), "-c", "Release", "-nologo", "-v", "q"])
    return code == 0, text


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "documents",
        nargs="*",
        type=Path,
        help="documents to sweep (default: every document under specs/)",
    )
    parser.add_argument(
        "--root",
        type=Path,
        default=DEFAULT_ROOT,
        help="scratch folder the trees are written to (default: .temp/corpus-sweep)",
    )
    parser.add_argument(
        "--keep",
        action="store_true",
        help="leave the scratch trees in place instead of removing them",
    )
    arguments = parser.parse_args()

    selected = arguments.documents or sorted(DEFAULT_SPECS.iterdir())
    found = documents([path.resolve() for path in selected])
    if not found:
        sys.exit(f"no OpenAPI document under {' '.join(str(path) for path in selected)}")

    root = arguments.root.resolve()
    if root.exists():
        shutil.rmtree(root)

    failures: list[str] = []
    rows: list[tuple[str, int, int, int, str]] = []
    try:
        for document in found:
            tree = root / project_name(document)
            code, text = run(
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
                    str(tree),
                    "--split-projects",
                    "--project-name",
                    project_name(document),
                ]
            )
            models = count(MODELS_RE, text)
            operations = count(OPERATIONS_RE, text)
            warnings = len(WARNING_RE.findall(text))
            if code != 0:
                failures.append(f"{document.name}: generate exited {code}")
                rows.append((document.name, models, operations, warnings, "generate failed"))
                print(text, flush=True)
                continue

            compiled, output = build(tree)
            if not compiled:
                failures.append(f"{document.name}: build failed")
                print(output, flush=True)
            rows.append((document.name, models, operations, warnings, "ok" if compiled else "build failed"))
    finally:
        if not arguments.keep and root.exists():
            shutil.rmtree(root, ignore_errors=True)

    width = max(len(name) for name, *_ in rows)
    for name, models, operations, warnings, result in rows:
        print(
            f"{name:<{width}}  models {models:>4}  operations {operations:>4}  "
            f"warnings {warnings:>3}  build {result}",
            flush=True,
        )

    if failures:
        sys.exit(f"sweep failed: {'; '.join(failures)}")
    print(f"sweep clean: {len(rows)} document(s).", flush=True)


if __name__ == "__main__":
    main()