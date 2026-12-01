#!/usr/bin/env python3
"""Sync the YouTrack client with the spec and apply every fix, in order.

With no step name it runs the whole pipeline, stopping at the first failure:

1. ``patch``        patch_openapi.py <spec> --in-place
2. ``generate``     kiota update -o .   (inside YouTrack_2026.3/), or
                    kiota generate -d <spec> ... on a tree with no lock
3. ``project``      ensure_project.py (writes the .csproj and .slnx when missing)
4. ``strip-global`` strip_global_prefix.py
5. ``rename``       rename_namespace.py
6. ``scaffold``     strip_conditional_compilation.py
7. ``hiding``       apply_hiding_modifiers.py (build, then fix CS0108)
8. ``build``        dotnet build YouTrack_2026.3.slnx

Every tool keeps its own CLI, and each one is reachable by step name with its
arguments passed straight through:

    python tools/sync_client.py                      # full pipeline
    python tools/sync_client.py list                 # show the steps
    python tools/sync_client.py patch --check
    python tools/sync_client.py rename --check
    python tools/sync_client.py scaffold --check
    python tools/sync_client.py hiding --check
    python tools/sync_client.py generate --clean-output
    python tools/sync_client.py build -c Release

The full pipeline needs only ``--spec``: ``--client`` defaults to the directory
whose kiota-lock.json points at that spec, and ``--solution`` to a ``.slnx`` of
the same name at the repository root. A single step may omit all three, and then
the tool's own default applies. Pipeline flags: ``--skip-generate``,
``--skip-build``, ``--drop-readonly``.
"""

from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TOOLS = ROOT / "tools"
SPEC = ROOT / "specs" / "YouTrack_2026.3.json"
CLIENT_ROOT = ROOT / "src" / "YouTrack_2026.3"


def solution_for(spec: Path) -> Path:
    """The solution is named after the spec and sits at the repository root."""
    return ROOT / f"{spec.stem}.slnx"


def client_for(spec: Path) -> Path | None:
    """The client is the kiota working copy whose lock file points at the spec."""
    for lock in sorted(ROOT.rglob("kiota-lock.json")):
        if any(part.startswith(".") for part in lock.relative_to(ROOT).parts):
            continue
        try:
            location = json.loads(lock.read_text(encoding="utf-8"))["descriptionLocation"]
        except (OSError, ValueError, KeyError):
            continue
        if (lock.parent / location).resolve() == spec:
            return lock.parent
    return None


@dataclass(frozen=True)
class Step:
    name: str
    aliases: tuple[str, ...]
    label: str
    command: tuple[str, ...]
    cwd: Path

    @property
    def matches(self) -> tuple[str, ...]:
        return (self.name, *self.aliases)


def build_steps(
    spec: Path | None = None,
    client: Path | None = None,
    solution: Path | None = None,
    drop_readonly: bool = False,
    skip_generate: bool = False,
    skip_build: bool = False,
) -> list[Step]:
    python = sys.executable
    spec_path = spec or SPEC
    client_path = client or CLIENT_ROOT
    solution_path = solution or solution_for(spec_path)
    # Strip steps only get an explicit root when one was supplied, so a step run
    # alone can still take the root as its own positional argument.
    roots = (str(client),) if client else ()

    patch = (python, str(TOOLS / "patch_openapi.py"), str(spec_path), "--in-place")
    if drop_readonly:
        patch += ("--drop-readonly",)

    steps = [Step("patch", ("spec",), "patch the OpenAPI export", patch, ROOT)]
    if not skip_generate:
        if (client_path / "kiota-lock.json").is_file():
            generate = Step(
                "generate",
                ("gen", "kiota"),
                "regenerate the client with kiota",
                ("kiota", "update", "-o", "."),
                client_path,
            )
        else:
            generate = Step(
                "generate",
                ("gen", "kiota"),
                "generate the client with kiota",
                (
                    "kiota",
                    "generate",
                    "-d",
                    str(spec_path),
                    "-l",
                    "CSharp",
                    "-c",
                    "ApiClient",
                    "-n",
                    "ApiSdk",
                    "-o",
                    str(client_path),
                ),
                ROOT,
            )
        steps.append(generate)
    steps += [
        Step(
            "project",
            ("csproj",),
            "write the client project and solution when missing",
            (
                python,
                str(TOOLS / "ensure_project.py"),
                *roots,
                "--solution",
                str(solution_path),
            ),
            ROOT,
        ),
        Step(
            "strip-global",
            ("global",),
            "strip global:: qualifiers",
            (python, str(TOOLS / "strip_global_prefix.py"), *roots),
            ROOT,
        ),
        Step(
            "rename",
            ("namespace",),
            "rename the generated namespace",
            (python, str(TOOLS / "rename_namespace.py"), *roots),
            ROOT,
        ),
        Step(
            "scaffold",
            ("conditional",),
            "strip conditional compilation and scaffolding",
            (python, str(TOOLS / "strip_conditional_compilation.py"), *roots),
            ROOT,
        ),
        Step(
            "hiding",
            ("new",),
            "add new from the build's CS0108 diagnostics",
            (
                python,
                str(TOOLS / "apply_hiding_modifiers.py"),
                *roots,
                "--solution",
                str(solution_path),
                "--no-verify",
            ),
            ROOT,
        ),
    ]
    if not skip_build:
        steps.append(
            Step(
                "build",
                ("verify",),
                "build the solution",
                ("dotnet", "build", str(solution_path)),
                ROOT,
            )
        )
    return steps


def find_step(steps: list[Step], name: str) -> Step | None:
    return next((step for step in steps if name in step.matches), None)


def resolve(executable: str) -> str | None:
    if Path(executable).is_absolute() or Path(executable).exists():
        return executable
    return shutil.which(executable)


def execute(step: Step, extra: tuple[str, ...] = (), position: str = "") -> int:
    command = [*step.command, *extra]
    executable = resolve(command[0])
    if executable is None:
        print(f"error: {command[0]!r} not found on PATH (needed for: {step.label})", file=sys.stderr)
        return 2
    command[0] = executable

    print(f"\n{position}{step.label}")
    print(f"    {' '.join(command)}")
    result = subprocess.run(command, cwd=step.cwd).returncode
    if result:
        print(f"error: {step.name} exited with code {result}", file=sys.stderr)
    return result


def render_steps(steps: list[Step]) -> str:
    lines = ["steps (run one with: python tools/sync_client.py <step> [arguments]):"]
    for step in steps:
        aliases = f"  (aliases: {', '.join(step.aliases)})" if step.aliases else ""
        lines.append(f"  {step.name:<13} {step.label}{aliases}")
    return "\n".join(lines)


def list_steps(steps: list[Step]) -> None:
    print(render_steps(steps))


def help_epilog(steps: list[Step]) -> str:
    return "\n\n".join(
        [
            render_steps(steps),
            "\n".join(
                [
                    "examples:",
                    "  python tools/sync_client.py --spec specs/YouTrack_2026.3.json",
                    "  python tools/sync_client.py --spec specs/YouTrack_2026.3.json --client src/YouTrack_2026.3 --solution YouTrack_2026.3.slnx --skip-generate",
                    "  python tools/sync_client.py list               list these steps",
                    "  python tools/sync_client.py scaffold --check   run one tool",
                    "  python tools/sync_client.py build -c Release   arguments pass straight through",
                ]
            ),
        ]
    )


def make_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description=__doc__.splitlines()[0],
        epilog=help_epilog(build_steps()),
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    parser.add_argument(
        "--spec",
        type=Path,
        metavar="PATH",
        help="OpenAPI document to patch (required for the full pipeline); kiota "
        "reads its own copy path from kiota-lock.json",
    )
    parser.add_argument(
        "--client",
        type=Path,
        metavar="DIR",
        help="generated client directory used for generation and the strip steps; "
        "defaults to the directory whose kiota-lock.json points at --spec, or "
        "else the spec's sibling directory named after it",
    )
    parser.add_argument(
        "--solution",
        type=Path,
        metavar="PATH",
        help="solution passed to the verification build; defaults to --spec with "
        "an .slnx suffix",
    )
    parser.add_argument(
        "--skip-generate",
        action="store_true",
        help="only reapply the fixes to the existing client",
    )
    parser.add_argument(
        "--skip-build", action="store_true", help="skip the verification build"
    )
    parser.add_argument(
        "--drop-readonly",
        action="store_true",
        help="pass --drop-readonly to patch_openapi.py",
    )
    return parser


def resolve_paths(
    parser: argparse.ArgumentParser, args: argparse.Namespace
) -> tuple[Path | None, Path | None, Path | None]:
    spec = args.spec.resolve() if args.spec else None
    client = args.client.resolve() if args.client else None
    solution = args.solution.resolve() if args.solution else None
    if client is not None and not client.is_dir():
        parser.error(f"not a directory: {args.client}")
    return spec, client, solution


def main(argv: list[str] | None = None) -> int:
    parser = make_parser()
    args, rest = parser.parse_known_args(argv)
    paths = resolve_paths(parser, args)

    if rest[:1] in (["list"], ["--list"]):
        list_steps(build_steps(*paths))
        return 0

    if rest and not rest[0].startswith("-"):
        step = find_step(build_steps(*paths), rest[0])
        if step is None:
            print(
                f"error: unknown step {rest[0]!r}; run 'python tools/sync_client.py list'",
                file=sys.stderr,
            )
            return 2
        return execute(step, tuple(rest[1:]))

    if rest:
        parser.error(f"unrecognized arguments: {' '.join(rest)}")

    spec, client, solution = paths
    if spec is None:
        parser.error("the full pipeline requires --spec")
    if client is None:
        client = client_for(spec) or spec.with_suffix("")
    if solution is None:
        solution = solution_for(spec)

    plan = build_steps(
        spec,
        client,
        solution,
        drop_readonly=args.drop_readonly,
        skip_generate=args.skip_generate,
        skip_build=args.skip_build,
    )
    for index, step in enumerate(plan, 1):
        result = execute(step, position=f"[{index}/{len(plan)}] ")
        if result:
            print(f"error: step {index} of {len(plan)} failed: {step.name}", file=sys.stderr)
            return result

    print(f"\nall {len(plan)} step(s) completed")
    return 0


if __name__ == "__main__":
    sys.exit(main())