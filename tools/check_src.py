#!/usr/bin/env python3
"""Regenerate the checked-in tree into a scratch folder and compare the two.

``src/`` is a run of the generator on ``specs/YouTrack_2026.3.json`` kept in the
repository so the published packages, the sample and the docs are all built
against the same code. Nothing checked that it still is: the generator moved and
the tree could drift for weeks before a release noticed. This script runs the
bare generate again — the same answers in ``apigen.config.json``, a scratch
folder instead of the repository root — and answers every file that differs, is
missing, or whose recorded hash no longer matches its text, so CI red means the
checked-in tree is no longer what the generator writes.

    python tools/check_src.py          # compare src/ with a fresh run
    python tools/check_src.py --keep   # leave the generated tree under .temp/src-check

A scaffold file the saved manifest does not record is the author's own: the
generator never rewrites a file that exists, so an edited csproj, or one with a
package value the answers cannot express, loses its entry and stays out of the
comparison. Everything the manifest does record — every generated file and every
scaffold file it owns — must match a fresh run byte for byte.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

import csharpforge

REPO_ROOT = Path(__file__).resolve().parent.parent
CONFIG = REPO_ROOT / "apigen.config.json"
CHECKED_IN = REPO_ROOT / "src"
DEFAULT_ROOT = REPO_ROOT / ".temp" / "src-check"
BUILD_DIRECTORIES = {"bin", "obj"}
MANIFEST_SUFFIX = ".apigen.manifest.json"


def run(command: list[str], folder: Path) -> tuple[int, str]:
    """Run a command from a folder and return the exit code and its combined output."""
    process = subprocess.Popen(
        command,
        cwd=folder,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    assert process.stdout is not None
    text = process.stdout.read()
    return process.wait(), text


def leaf_files(root: Path) -> set[str]:
    """Every file a tree holds, relative and with forward slashes, without build intermediates."""
    return {
        path.relative_to(root).as_posix()
        for path in root.rglob("*")
        if path.is_file() and not BUILD_DIRECTORIES.intersection(path.relative_to(root).parts)
    }


def folded_hash(path: Path) -> str:
    """The hash the manifest records: the bytes with CRLF folded to LF, wherever the tree was checked out."""
    return hashlib.sha256(path.read_bytes().replace(b"\r\n", b"\n")).hexdigest()


def manifest_of(root: Path) -> dict:
    """The one run record a tree holds."""
    found = sorted(root.glob("*" + MANIFEST_SUFFIX))
    if len(found) != 1:
        raise SystemExit(f"expected one {MANIFEST_SUFFIX} under {root}, found {len(found)}")
    return json.loads(found[0].read_text(encoding="utf-8"))


def relocated(folder: Path) -> dict:
    """The saved answers, with the paths they name pointed at this repository from the scratch folder."""
    answers = json.loads(CONFIG.read_text(encoding="utf-8"))

    def relative(path: str) -> str:
        return os.path.relpath(REPO_ROOT / path, folder).replace(os.sep, "/")

    answers["Spec"]["Path"] = relative(answers["Spec"]["Path"])
    domains = (answers.get("Generation") or {}).get("ModelDomainsFile")
    if domains:
        answers["Generation"]["ModelDomainsFile"] = relative(domains)
    return answers


def generate(root: Path) -> Path:
    """Run the bare generate in the scratch folder and answer the tree it wrote."""
    if root.exists():
        shutil.rmtree(root)
    root.mkdir(parents=True)
    (root / "apigen.config.json").write_text(
        json.dumps(relocated(root), indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
    )
    code, text = run(
        ["dotnet", "run", "--project", str(csharpforge.cli_project()), "-c", "Release", "--", "generate"],
        root,
    )
    if code != 0:
        print(text, flush=True)
        sys.exit(f"generate exited {code} in {root}")
    tree = root / "src"
    if not tree.is_dir():
        print(text, flush=True)
        sys.exit(f"generate wrote no src tree in {root}")
    return tree


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "--root",
        type=Path,
        default=DEFAULT_ROOT,
        help="scratch folder the fresh tree is written to (default: .temp/src-check)",
    )
    parser.add_argument(
        "--keep",
        action="store_true",
        help="leave the scratch tree in place instead of removing it",
    )
    arguments = parser.parse_args()

    root = arguments.root.resolve()
    try:
        tree = generate(root)
        fresh = {path: (tree / path).read_bytes() for path in leaf_files(tree)}
    finally:
        if not arguments.keep and root.exists():
            shutil.rmtree(root, ignore_errors=True)

    recorded = manifest_of(CHECKED_IN)
    written = leaf_files(CHECKED_IN)
    scaffold_paths = {entry["path"] for entry in recorded["scaffold"]}
    # The run record is the run's own output too, though it cannot list itself.
    manifest_paths = {path for path in fresh if path.endswith(MANIFEST_SUFFIX)}
    owned = scaffold_paths | {entry["path"] for entry in recorded["generated"]} | manifest_paths
    authored = sorted(set(fresh) - owned)

    failures: list[tuple[str, str]] = []
    for path in sorted(set(fresh) - set(authored)):
        if path in manifest_paths:
            continue
        if path not in written:
            failures.append(("missing", path))
        elif (CHECKED_IN / path).read_bytes() != fresh[path]:
            failures.append(("differs", path))

    for path in sorted(manifest_paths):
        if path not in written:
            failures.append(("missing", path))
            continue
        fresh_manifest = json.loads(fresh[path].decode("utf-8"))
        expected_manifest = dict(fresh_manifest)
        expected_manifest["scaffold"] = [
            entry for entry in fresh_manifest["scaffold"] if entry["path"] not in authored
        ]
        actual_manifest = json.loads((CHECKED_IN / path).read_text(encoding="utf-8"))
        if actual_manifest != expected_manifest:
            failures.append(("differs", path))

    for path in sorted(written - set(fresh)):
        failures.append(("stale", path))

    for entry in recorded["scaffold"] + recorded["generated"]:
        file = CHECKED_IN / entry["path"]
        if file.is_file() and folded_hash(file) != entry["sha256"]:
            failures.append(("manifest hash", entry["path"]))

    if failures:
        width = max(len(kind) for kind, _ in failures)
        print("src/ is not what the generator writes:", flush=True)
        for kind, path in failures:
            print(f"  {kind:<{width}}  {path}", flush=True)
        sys.exit(f"src moved: {len(failures)} file(s)")

    scaffold = len(set(fresh) & scaffold_paths)
    generated = len(set(fresh) - scaffold_paths - manifest_paths)
    print(
        f"src clean: {generated} generated file(s) and {scaffold} scaffold file(s) "
        f"match a fresh run.",
        flush=True,
    )
    if authored:
        print(f"the author's own: {', '.join(authored)}", flush=True)


if __name__ == "__main__":
    main()