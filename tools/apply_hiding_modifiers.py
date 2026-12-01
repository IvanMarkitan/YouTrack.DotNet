#!/usr/bin/env python3
"""Add ``new`` where the compiler reports a member hiding an inherited one.

The spec declares duplicate ``allOf`` members, so Kiota emits properties that
redeclare a base-class member and the build reports ``CS0108`` for each. This
script builds the solution, parses those diagnostics, inserts ``new `` after
``public `` on the reported declarations, and rebuilds to confirm the fix.

Run it after every ``kiota generate`` / ``kiota update``:

    python tools/apply_hiding_modifiers.py             # default: src/YouTrack.DotNet/
    python tools/apply_hiding_modifiers.py <dir>       # custom generated root
    python tools/apply_hiding_modifiers.py --check     # verify only, exit 1 if found

Only declarations the compiler flags inside the given root are touched, and
only by inserting ``new `` after ``public ``; BOMs, line endings, and the rest
of the line are untouched. The build runs with ``--no-incremental`` so a stale
binary cannot hide the warnings. The script exits 2 when the build fails or a
reported line has nothing to patch, and is idempotent once the warnings are gone.
``--no-verify`` skips the rebuild after patching, for a caller that builds next.
"""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path

DEFAULT_ROOT = Path(__file__).resolve().parent.parent / "src" / "YouTrack.DotNet"
DIAGNOSTIC = re.compile(
    rb"^(?P<path>.+?)\((?P<line>\d+),(?P<column>\d+)\): warning CS0108: "
    rb"'(?P<owner>[^']+)' hides inherited member"
)
PUBLIC = re.compile(rb"(?P<prefix>^[ \t]*public )(?!new\b)")


def build(solution: Path) -> subprocess.CompletedProcess[bytes]:
    command = ["dotnet", "build", str(solution), "--no-incremental", "-nologo", "-v:quiet"]
    return subprocess.run(command, capture_output=True)


def hidden_members(output: bytes) -> list[tuple[Path, int, str]]:
    found = []
    for line in output.splitlines():
        match = DIAGNOSTIC.match(line.strip())
        if match:
            found.append(
                (
                    Path(match.group("path").decode("utf-8", "replace")),
                    int(match.group("line")),
                    match.group("owner").decode("utf-8", "replace"),
                )
            )
    return found


def inside(root: Path, path: Path) -> Path | None:
    candidate = path if path.is_absolute() else Path.cwd() / path
    try:
        candidate.resolve().relative_to(root)
    except ValueError:
        return None
    return candidate.resolve()


def patch(path: Path, line_number: int) -> bool:
    """Insert ``new `` on the reported declaration line."""
    parts = path.read_bytes().split(b"\n")
    index = line_number - 1
    if index >= len(parts):
        return False
    match = PUBLIC.match(parts[index])
    if not match:
        return False
    prefix = match.group("prefix")
    parts[index] = prefix + b"new " + parts[index][len(prefix) :]
    path.write_bytes(b"\n".join(parts))
    return True


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "root",
        nargs="?",
        type=Path,
        default=DEFAULT_ROOT,
        help=f"generated source root (default: {DEFAULT_ROOT})",
    )
    parser.add_argument(
        "--solution",
        type=Path,
        help="solution to build (default: the root with an .slnx suffix)",
    )
    parser.add_argument("--check", action="store_true", help="verify without writing")
    parser.add_argument(
        "--no-verify",
        action="store_true",
        help="skip the rebuild after patching; the caller verifies",
    )
    args = parser.parse_args(argv)

    root: Path = args.root.resolve()
    if not root.is_dir():
        parser.error(f"not a directory: {root}")
    solution = args.solution.resolve() if args.solution else root.parent / f"{root.name}.slnx"
    if not solution.is_file():
        parser.error(f"no solution to build: {solution}")

    result = build(solution)
    output = result.stdout + result.stderr
    if result.returncode:
        sys.stderr.write(output.decode("utf-8", "replace"))
        print("error: build failed; fix the errors before the hiding step", file=sys.stderr)
        return 2

    targets: list[tuple[Path, int, str]] = []
    for path, line, owner in hidden_members(output):
        resolved = inside(root, path)
        if resolved is None or not resolved.is_file():
            print(f"error: {path}({line}) is outside {root}", file=sys.stderr)
            return 2
        targets.append((resolved, line, owner))
    targets = sorted(set(targets), key=lambda target: (str(target[0]), target[1]))

    if not targets:
        print(f"clean: no CS0108 warnings under {root}")
        return 0

    if args.check:
        for path, line, owner in targets:
            print(f"  {path.relative_to(root)}:{line} {owner}")
        files = len({path for path, _, _ in targets})
        print(f"found {len(targets)} hidden member(s) without new in {files} file(s)")
        return 1

    for path, line, owner in targets:
        if not patch(path, line):
            print(
                f"error: {path.relative_to(root)}:{line}: no public declaration to patch ({owner})",
                file=sys.stderr,
            )
            return 2
    files = len({path for path, _, _ in targets})
    print(f"added new to {len(targets)} member(s) in {files} file(s)")
    if args.no_verify:
        print("verification left to the caller")
        return 0

    verify = build(solution)
    remaining = [warning for warning in hidden_members(verify.stdout + verify.stderr) if inside(root, warning[0])]
    if verify.returncode or remaining:
        sys.stderr.write((verify.stdout + verify.stderr).decode("utf-8", "replace"))
        print(f"error: {len(remaining)} CS0108 warning(s) remain after the fix", file=sys.stderr)
        return 2
    print("rebuild: no CS0108 warnings left")
    return 0


if __name__ == "__main__":
    sys.exit(main())