#!/usr/bin/env python3
"""Write the client project and solution when they are missing.

``kiota generate`` writes sources and a lock file but no project, so a clean
tree has nothing to build. This step writes ``<root>/<root name>.csproj``
(the Kiota packages pinned by ``KIOTA_VERSION``, pinned ``AssemblyName``) and,
when missing, ``<root>.slnx`` with that project added. Existing files are never
rewritten, so hand-edited settings survive, and the step is idempotent.

    python tools/ensure_project.py            # default: src/YouTrack.DotNet/
    python tools/ensure_project.py <dir>      # custom generated root
    python tools/ensure_project.py --check    # verify only, exit 1 if missing
"""

from __future__ import annotations

import argparse
import subprocess
import sys
from pathlib import Path

DEFAULT_ROOT = Path(__file__).resolve().parent.parent / "src" / "YouTrack.DotNet"
KIOTA_VERSION = "2.2.0"
PACKAGES = (
    "Microsoft.Kiota.Abstractions",
    "Microsoft.Kiota.Serialization.Form",
    "Microsoft.Kiota.Serialization.Json",
    "Microsoft.Kiota.Serialization.Multipart",
    "Microsoft.Kiota.Serialization.Text",
)
PROJECT_TEMPLATE = """<Project Sdk="Microsoft.NET.Sdk">

    <PropertyGroup>
        <TargetFramework>net10.0</TargetFramework>
        <AssemblyName>{assembly}</AssemblyName>
        <Nullable>enable</Nullable>
        <ImplicitUsings>enable</ImplicitUsings>
    </PropertyGroup>

    <ItemGroup>
{packages}
    </ItemGroup>

</Project>
"""


def project_for(root: Path) -> Path:
    return root / f"{root.name}.csproj"


def project_text(root: Path) -> str:
    packages = "\n".join(
        f'        <PackageReference Include="{package}" Version="{KIOTA_VERSION}" />'
        for package in PACKAGES
    )
    return PROJECT_TEMPLATE.format(assembly=root.name, packages=packages)


def solution_projects(solution: Path) -> list[str]:
    result = subprocess.run(
        ["dotnet", "sln", str(solution), "list"], capture_output=True, text=True
    )
    if result.returncode:
        return []
    return [line.strip() for line in result.stdout.splitlines() if line.strip().endswith(".csproj")]


def add_project(solution: Path, project: Path) -> bool:
    result = subprocess.run(
        ["dotnet", "sln", str(solution), "add", str(project)],
        capture_output=True,
        text=True,
    )
    if result.returncode:
        print(result.stdout + result.stderr, file=sys.stderr)
    return result.returncode == 0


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
        help="solution to create or update (default: the root with an .slnx suffix)",
    )
    parser.add_argument("--check", action="store_true", help="verify without writing")
    args = parser.parse_args(argv)

    root: Path = args.root.resolve()
    if not root.is_dir():
        parser.error(f"not a directory: {root}")
    solution = args.solution.resolve() if args.solution else root.parent / f"{root.name}.slnx"
    project = project_for(root)

    missing_project = not project.is_file()
    missing_solution = not solution.is_file()
    missing_member = not missing_solution and project.name not in " ".join(
        solution_projects(solution)
    )

    if args.check:
        if not (missing_project or missing_solution or missing_member):
            print(f"clean: {project.name} is in {solution.name}")
            return 0
        if missing_project:
            print(f"  missing project: {project}")
        if missing_solution:
            print(f"  missing solution: {solution}")
        elif missing_member:
            print(f"  {project.name} is not in {solution}")
        return 1

    if missing_project:
        project.write_text(project_text(root), encoding="utf-8")
        print(f"wrote {project.name}")

    if missing_solution:
        solution_format = "slnx" if solution.suffix.lower() == ".slnx" else "sln"
        result = subprocess.run(
            ["dotnet", "new", "sln", "--name", solution.stem, "--format", solution_format, "-o", str(solution.parent)],
            capture_output=True,
            text=True,
        )
        if result.returncode:
            print(result.stdout + result.stderr, file=sys.stderr)
            print(f"error: could not create {solution}", file=sys.stderr)
            return 2
        print(f"wrote {solution.name}")

    if (missing_solution or missing_member) and not add_project(solution, project):
        print(f"error: could not add {project.name} to {solution.name}", file=sys.stderr)
        return 2

    if missing_project or missing_solution or missing_member:
        print(f"project ready: {project.name} in {solution.name}")
    else:
        print(f"clean: {project.name} is in {solution.name}")
    return 0


if __name__ == "__main__":
    sys.exit(main())