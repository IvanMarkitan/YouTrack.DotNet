"""Locate the CSharpForge checkout whose CLI and schemas these scripts drive.

The generator has its own repository, so nothing here builds it any more. The
checkout is found through ``CSHARPFORGE_ROOT`` — CI sets it to the path of the
checkout step — and falls back to the clone under ``tools/CSharpForge``, which
is git-ignored, so a working copy needs no environment at all.

    gh repo clone IvanMarkitan/CSharpForge tools/CSharpForge
    setx CSHARPFORGE_ROOT C:\\src\\CSharpForge
    python tools/check_src.py
"""

from __future__ import annotations

import os
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_CHECKOUT = REPO_ROOT / "tools" / "CSharpForge"

# The checkout's layout after the port: hosts carry the entry points, providers
# the input front-ends. Both are checked so a stale checkout fails loudly
# instead of generating with a tree that predates the restructure.
CLI_PROJECT = Path("src") / "Hosts" / "CSharpForge.Cli" / "CSharpForge.Cli.csproj"
SCHEMAS = Path("src") / "Providers" / "CSharpForge.OpenApi" / "Validation"


def root() -> Path:
    """The generator checkout, refusing a path that does not hold the CLI project."""
    configured = os.environ.get("CSHARPFORGE_ROOT")
    checkout = Path(configured).expanduser() if configured else DEFAULT_CHECKOUT
    checkout = checkout.resolve()
    if not (checkout / CLI_PROJECT).is_file():
        raise SystemExit(
            f"no CSharpForge checkout at {checkout}; set CSHARPFORGE_ROOT to a checkout of "
            "https://github.com/IvanMarkitan/CSharpForge"
        )
    return checkout


def cli_project() -> Path:
    """The CLI project the generation commands run."""
    return root() / CLI_PROJECT.parent


def schemas() -> Path:
    """The folder holding the vendored official OpenAPI schemas."""
    return root() / SCHEMAS
