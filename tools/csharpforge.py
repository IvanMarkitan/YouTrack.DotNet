"""Locate the CSharpForge checkout whose CLI and schemas these scripts drive.

The generator has its own repository, so nothing here builds it any more. The
checkout is found through ``CSHARPFORGE_ROOT`` — CI sets it to the path of the
checkout step — and falls back to the local split checkout under ``.temp`` so a
working copy needs no environment at all.

    set CSHARPFORGE_ROOT=C:\\src\\CSharpForge
    python tools/check_src.py
"""

from __future__ import annotations

import os
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_CHECKOUT = REPO_ROOT / ".temp" / "split" / "OpenApiDotNetCodeGen"


def root() -> Path:
    """The generator checkout, refusing a path that does not hold the library and CLI."""
    configured = os.environ.get("CSHARPFORGE_ROOT")
    checkout = Path(configured).expanduser() if configured else DEFAULT_CHECKOUT
    checkout = checkout.resolve()
    if not (checkout / "src" / "CSharpForge.Cli" / "CSharpForge.Cli.csproj").is_file():
        raise SystemExit(
            f"no CSharpForge checkout at {checkout}; set CSHARPFORGE_ROOT to a checkout of "
            "https://github.com/IvanMarkitan/CSharpForge"
        )
    return checkout


def cli_project() -> Path:
    """The CLI project the generation commands run."""
    return root() / "src" / "CSharpForge.Cli"


def schemas() -> Path:
    """The folder holding the vendored official OpenAPI schemas."""
    return root() / "src" / "CSharpForge" / "Schemas"
