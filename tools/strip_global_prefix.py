#!/usr/bin/env python3
"""Remove the ``global::`` namespace qualifier from the Kiota-generated client.

Kiota emits every type reference as ``global::ApiSdk.Models.Foo``. The
qualifier is redundant inside the generated namespaces and makes the sources
noisy, so this script rewrites the generated ``.cs`` files in place.

Run it after every ``kiota generate`` / ``kiota update``:

    python tools/strip_global_prefix.py            # default: src/YouTrack.DotNet/
    python tools/strip_global_prefix.py <dir>      # custom generated root
    python tools/strip_global_prefix.py --check    # verify only, exit 1 if found

The rewrite is byte-preserving apart from the removed token, so BOMs, line
endings, and ``#if`` directives are untouched. ``bin``/``obj`` are skipped, so
build artifacts are never rewritten. The script is idempotent.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

QUALIFIER = b"global::"
DEFAULT_ROOT = Path(__file__).resolve().parent.parent / "src" / "YouTrack.DotNet"
SKIP_DIRS = {"bin", "obj"}


def find_sources(root: Path) -> list[Path]:
    return sorted(
        path
        for path in root.rglob("*.cs")
        if path.is_file() and not SKIP_DIRS.intersection(path.parts)
    )


def find_offenders(root: Path) -> list[tuple[Path, int]]:
    offenders: list[tuple[Path, int]] = []
    for path in find_sources(root):
        count = path.read_bytes().count(QUALIFIER)
        if count:
            offenders.append((path, count))
    return offenders


def check(root: Path, list_files: bool = True) -> int:
    offenders = find_offenders(root)
    if not offenders:
        print(f"clean: no {QUALIFIER.decode()} qualifiers under {root}")
        return 0

    if list_files:
        for path, count in offenders:
            print(f"  {path.relative_to(root)}: {count}")
    total = sum(count for _, count in offenders)
    print(f"found {QUALIFIER.decode()} in {len(offenders)} file(s), {total} occurrence(s)")
    return 1


def strip(root: Path) -> int:
    files = find_sources(root)
    if not files:
        print(f"error: no .cs files under {root}", file=sys.stderr)
        return 2

    changed = 0
    removed = 0
    for path in files:
        data = path.read_bytes()
        count = data.count(QUALIFIER)
        if not count:
            continue
        path.write_bytes(data.replace(QUALIFIER, b""))
        changed += 1
        removed += count

    print(f"stripped {removed} qualifier(s) from {changed} of {len(files)} file(s)")
    return check(root, list_files=False)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "root",
        nargs="?",
        type=Path,
        default=DEFAULT_ROOT,
        help=f"generated source root (default: {DEFAULT_ROOT})",
    )
    parser.add_argument("--check", action="store_true", help="verify without writing")
    args = parser.parse_args(argv)

    root: Path = args.root
    if not root.is_dir():
        parser.error(f"not a directory: {root}")

    if args.check:
        return check(root)
    return strip(root)


if __name__ == "__main__":
    sys.exit(main())