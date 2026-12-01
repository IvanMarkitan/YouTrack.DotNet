#!/usr/bin/env python3
"""Rename the namespace root Kiota generates to the project's own namespace.

Kiota names every generated namespace after ``clientNamespaceName`` in
``kiota-lock.json`` (``ApiSdk``), while this project keeps its own root
namespace (for example ``YouTrack.json`` -> ``YouTrack``). Regeneration
therefore turns ``namespace YouTrackApi.Models`` back into
``namespace ApiSdk.Models`` on every file, including ``using`` directives and
fully-qualified type references.

This script rewrites that token in place. The source comes from the lock file;
the target is the project (``.csproj``) name, falling back to the main spec
file's name as recorded in the lock's ``descriptionLocation``. A name
that is not a legal C# identifier — ``YouTrack_2026.3``, say — is sanitized
to ``YouTrack_2026_3`` (every other character becomes ``_``), so a spec whose
stem carries a dot still yields sources that compile.

Run it after every ``kiota generate`` / ``kiota update``:

    python tools/rename_namespace.py                 # default: src/YouTrack.DotNet/
    python tools/rename_namespace.py <dir>           # custom generated root
    python tools/rename_namespace.py --check         # verify only, exit 1 if found

Only namespace references are renamed — ``NAME.Foo`` qualifiers, ``using``
directives, doc ``cref``s and the ``namespace NAME`` declaration itself — so
prose such as "the REST API" is left alone. BOMs, line endings, and everything
else are untouched. ``bin``/``obj`` are skipped, so build artifacts are never
rewritten. The script is idempotent.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

DEFAULT_ROOT = Path(__file__).resolve().parent.parent / "src" / "YouTrack.DotNet"
DEFAULT_SOURCE = "ApiSdk"
SKIP_DIRS = {"bin", "obj"}
INVALID_IDENTIFIER = re.compile(r"[^0-9A-Za-z_]")


def find_sources(root: Path) -> list[Path]:
    return sorted(
        path
        for path in root.rglob("*.cs")
        if path.is_file() and not SKIP_DIRS.intersection(path.parts)
    )


def lock_namespace(root: Path) -> str:
    lock = root / "kiota-lock.json"
    try:
        data = json.loads(lock.read_text(encoding="utf-8-sig"))
    except (OSError, json.JSONDecodeError):
        return DEFAULT_SOURCE
    value = data.get("clientNamespaceName")
    return value if isinstance(value, str) and value else DEFAULT_SOURCE


def spec_name(root: Path) -> str | None:
    """Name of the main spec file, as recorded in the lock's descriptionLocation."""
    lock = root / "kiota-lock.json"
    try:
        data = json.loads(lock.read_text(encoding="utf-8-sig"))
    except (OSError, json.JSONDecodeError):
        return None
    location = data.get("descriptionLocation")
    if not isinstance(location, str) or not location:
        return None
    return Path(location.replace("\\", "/")).stem or None


def project_name(root: Path) -> str | None:
    for project in sorted(root.glob("*.csproj")):
        return project.stem
    return None


def namespace_for(name: str) -> str:
    """Turn a file name into a legal C# namespace root.

    Kiota writes a single identifier as the root (``ApiSdk.Foo``), so a stem
    such as ``YouTrack_2026.3`` has to lose its dot or the compiler reads
    ``using YouTrack_2026`` and fails on every file.
    """
    cleaned = INVALID_IDENTIFIER.sub("_", name)
    if not cleaned or cleaned[0].isdigit():
        cleaned = f"_{cleaned}"
    return cleaned


def pattern_for(name: str) -> re.Pattern[bytes]:
    """Match the token only as a namespace: ``NAME.Foo`` or ``namespace NAME``.

    Plain word-boundary matching would also rewrite prose such as "the REST
    API", so a bare token is not enough.
    """
    token = re.escape(name.encode())
    return re.compile(token + rb"(?=\.\w)" + rb"|(?<=namespace\s)" + token + rb"(?=[\s;{])")


def check(root: Path, source: str, target: str, list_files: bool = True) -> int:
    source_pattern = pattern_for(source)
    offenders: list[tuple[Path, int]] = []
    for path in find_sources(root):
        count = len(source_pattern.findall(path.read_bytes()))
        if count:
            offenders.append((path, count))

    if not offenders:
        print(f"clean: no {source} namespace under {root}")
        return 0

    if list_files:
        for path, count in offenders:
            print(f"  {path.relative_to(root)}: {count}")
    total = sum(count for _, count in offenders)
    print(f"found {source} in {len(offenders)} file(s), {total} reference(s) (target: {target})")
    return 1


def rename(root: Path, source: str, target: str) -> int:
    files = find_sources(root)
    if not files:
        print(f"error: no .cs files under {root}", file=sys.stderr)
        return 2

    source_pattern = pattern_for(source)
    replacement = target.encode()
    changed = 0
    total = 0
    for path in files:
        data = path.read_bytes()
        rewritten, count = source_pattern.subn(replacement, data)
        if not count:
            continue
        path.write_bytes(rewritten)
        changed += 1
        total += count

    print(f"renamed {source} -> {target}: {total} reference(s) in {changed} of {len(files)} file(s)")
    return check(root, source, target, list_files=False)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "root",
        nargs="?",
        type=Path,
        default=DEFAULT_ROOT,
        help=f"generated source root (default: {DEFAULT_ROOT})",
    )
    parser.add_argument("--from", dest="source", help=argparse.SUPPRESS)
    parser.add_argument("--to", dest="target", help=argparse.SUPPRESS)
    parser.add_argument("--check", action="store_true", help="verify without writing")
    args = parser.parse_args(argv)

    root: Path = args.root
    if not root.is_dir():
        parser.error(f"not a directory: {root}")

    source = args.source or lock_namespace(root)
    if args.target:
        target = args.target
    else:
        target = project_name(root) or spec_name(root)
        if not target:
            parser.error(f"no .csproj under {root}; pass --to to name the namespace")
        legal = namespace_for(target)
        if legal != target:
            print(f"note: {target!r} is not a legal C# namespace; using {legal!r}")
            target = legal
    if source == target:
        print(f"nothing to do: the lock and the project both use {source}")
        return 0

    if args.check:
        return check(root, source, target)
    return rename(root, source, target)


if __name__ == "__main__":
    sys.exit(main())