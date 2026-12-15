#!/usr/bin/env python3
"""Regenerate the reference pages of the wiki from the generated client.

``docs/wiki/`` mixes hand-written prose (Home, Getting-Started, Authentication, ...)
with pages that mirror the generated code: one ``API-<Group>.md`` per resource
group, an ``API-Reference.md`` index, a ``Models.md`` table, and the API links
in ``_Sidebar.md``. This script rebuilds only the mirror, so the reference
cannot drift from ``Models/`` and ``Features/`` after a spec bump.

    python tools/generate_wiki.py                  # rewrite the reference pages
    python tools/generate_wiki.py --check          # verify only, exit 1 on drift
    python tools/generate_wiki.py --output path/to/wiki

The client root defaults to ``src/YouTrack.DotNet/``, the contracts root to
``src/YouTrack.DotNet.Contracts/`` and the output to ``docs/wiki/``. Only
files the script owns are touched: prose pages are never read or rewritten, and
an ``API-*.md`` page whose group no longer exists is removed. Output uses LF;
``--check`` ignores CRLF so a working tree normalised by git still verifies
clean. ``bin``/``obj`` are skipped while scanning, so build artifacts are never
parsed.
"""

from __future__ import annotations

import argparse
import re
import sys
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_CLIENT = REPO_ROOT / "src" / "YouTrack.DotNet"
DEFAULT_CONTRACTS = REPO_ROOT / "src" / "YouTrack.DotNet.Contracts"
DEFAULT_OUTPUT = REPO_ROOT / "docs" / "wiki"
SKIP_DIRS = {"bin", "obj"}

METHOD_RE = re.compile(r"^    public async Task(?:<(?P<ret>.+)>)? (?P<name>\w+)\($")
REMARKS_RE = re.compile(r"/// <remarks>HTTP (?P<verb>[A-Z]+) (?P<path>\S+)\.</remarks>")
CLASS_RE = re.compile(r"^public partial record (?P<name>\w+)(?: : (?P<base>\w+))?$")
MEMBER_RE = re.compile(
    r"^    public (?:required )?(?P<type>[^\s]+) (?P<name>\w+) \{ get; init; \}"
)
DISCRIMINATOR_RE = re.compile(r"^\[JsonPolymorphic\(")
DERIVED_TYPE_RE = re.compile(r"^\[JsonDerivedType\(")

# Editorial names for the resource groups. A group the map does not know falls
# back to a camel-case split, so a new spec still produces a usable page.
GROUP_TITLES = {
    "Activities": "Activities",
    "ActivitiesPage": "Activities page",
    "Admin": "Admin",
    "Agiles": "Agile boards",
    "Articles": "Knowledge base articles",
    "AssignedRoles": "Assigned roles",
    "Commands": "Commands",
    "Groups": "User groups",
    "IssueLinkTypes": "Issue link types",
    "Issues": "Issues",
    "IssuesGetter": "Issues getter",
    "Permissions": "Permissions",
    "Roles": "Roles",
    "SavedQueries": "Saved queries",
    "Search": "Search",
    "Tags": "Tags",
    "Users": "Users",
    "WorkItems": "Work items",
}

SIDEBAR_HEAD = """**YouTrack.DotNet**

* [Home](Home)
* [Getting started](Getting-Started)
* [Releases](Releases)
* [Upgrading](Upgrading)
* [Cookbook](Cookbook)
* [Authentication](Authentication)
* [Project layout](Project-Layout)
* [Client internals](Client-Internals)

**Reference**

* [API reference](API-Reference)"""

SIDEBAR_TAIL = """* [Models](Models)
* [Polymorphism](Polymorphism)

**Working on the client**

* [Regenerating](Regenerating)
* [Testing](Testing)
* [Troubleshooting](Troubleshooting)"""


@dataclass(frozen=True)
class Operation:
    name: str
    returns: str
    params: tuple[str, ...]
    verb: str
    route: str


@dataclass(frozen=True)
class Model:
    name: str
    domain: str
    base: str
    derived: int


def read_text(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def source_files(directory: Path, pattern: str) -> list[Path]:
    # Sort by bare file name so the output does not depend on the platform's
    # path comparison rules (Windows ignores case when comparing Path objects).
    return sorted(
        (
            path
            for path in directory.rglob(pattern)
            if path.is_file() and not SKIP_DIRS.intersection(path.parts)
        ),
        key=lambda path: path.name,
    )


def split_param(raw: str) -> tuple[str, str | None, str | None]:
    """Split ``Type? name = default`` into name, type and default."""
    raw = raw.strip().rstrip(",")
    if " = " in raw:
        signature, default = raw.split(" = ", 1)
        default = default.strip()
    else:
        signature, default = raw, None
    signature = signature.strip()
    if " " not in signature:
        return signature, None, default
    type_name, name = signature.rsplit(" ", 1)
    return name, type_name.strip(), default


def display_type(value: str) -> str:
    """The generated SDK qualifies contract types; pages show the short name."""
    return value.replace("global::YouTrack.DotNet.Contracts.", "")


def format_params(params: tuple[str, ...]) -> str:
    cells = []
    for raw in params:
        name, type_name, default = split_param(raw)
        if name == "configureRequest":
            # The hook is on every method, so the page states it once instead of in every row.
            continue
        if type_name is None:
            cells.append(f"`{name}`")
        elif name == "fields" and default is not None:
            # The selector is hundreds of characters; the page says so instead.
            cells.append(f"`fields: {display_type(type_name)} = <spec selector>`")
        else:
            cells.append(f"`{name}: {display_type(type_name)}`")
    return "<br>".join(cells) if cells else "—"


def read_operations(path: Path) -> list[Operation]:
    lines = read_text(path).splitlines()
    operations = []
    for index, line in enumerate(lines):
        match = METHOD_RE.match(line)
        if match is None:
            continue

        cursor = index + 1
        params: list[str] = []
        while cursor < len(lines) and not lines[cursor].startswith("    )"):
            params.append(lines[cursor])
            cursor += 1

        verb = route = ""
        for probe in range(index - 1, max(index - 40, 0), -1):
            found = REMARKS_RE.search(lines[probe])
            if found is not None:
                verb, route = found.group("verb"), found.group("path")
                break

        operations.append(
            Operation(
                name=match.group("name"),
                returns=(match.group("ret") or "void").strip(),
                params=tuple(params),
                verb=verb,
                route=route,
            )
        )
    return operations


def read_models(directory: Path) -> list[Model]:
    models = []
    for path in source_files(directory, "*.cs"):
        name = path.stem
        base = ""
        derived = 0
        polymorphic = False
        declared = False
        for line in read_text(path).splitlines():
            declaration = CLASS_RE.match(line)
            if declaration is not None:
                declared = True
                base = declaration.group("base") or ""
            if DISCRIMINATOR_RE.match(line):
                polymorphic = True
            elif DERIVED_TYPE_RE.match(line):
                derived += 1
        if polymorphic:
            # The first entry names the base itself, so the table counts its subtypes.
            derived = max(derived - 1, 0)
        if not declared:
            # A `<Operation>Parameters` record is a request type, not a schema of the
            # document, so it is not part of the model table.
            continue
        models.append(Model(name=name, domain=path.parent.name, base=base, derived=derived))
    return models


def group_title(group: str) -> str:
    if group in GROUP_TITLES:
        return GROUP_TITLES[group]
    words = re.findall(r"[A-Z][a-z0-9]*", group) or [group]
    return " ".join(words)


def group_prefix(group: str) -> str:
    # The generator splits operations by their first path segment, so the
    # camel-cased group name is the segment itself.
    return group[:1].lower() + group[1:]


def build_group_page(group: str, operations: list[Operation]) -> str:
    title = group_title(group)
    prefix = group_prefix(group)
    plural = "s" if len(operations) != 1 else ""

    routes = [operation.route for operation in operations if operation.route]
    if routes and not any(route.lstrip("/").startswith(prefix) for route in routes):
        print(
            f"warning: {group} has no route under /{prefix}; check the title map",
            file=sys.stderr,
        )

    lines = [f"# {title}", ""]
    lines.append(
        f"`{len(operations)}` operation{plural} generated for the `/{prefix}` part of the API. "
        "Every method is declared on [`YouTrackClient`](Getting-Started#the-client-object) and on "
        "the [`IYouTrackApi`](Getting-Started#the-api-interface) interface."
    )
    lines += ["", "Back to the [API reference index](API-Reference).", ""]
    lines += ["| Method | HTTP | Parameters | Returns |", "| --- | --- | --- | --- |"]

    for operation in operations:
        params = format_params(operation.params)
        verb = operation.verb or "—"
        endpoint = f"`{verb} {operation.route}`" if operation.route else verb
        result = "`void`" if operation.returns == "void" else f"`{display_type(operation.returns)}`"
        lines.append(f"| `{operation.name}` | {endpoint} | {params} | {result} |")

    signature = " ".join(param for operation in operations for param in operation.params)
    notes = []
    if "string? fields" in signature:
        notes.append(
            "Omit `fields` to use the selector embedded from the spec; pass your own to "
            "request a narrower or wider payload."
        )
    if "int? skip" in signature:
        notes.append("`skip` and `top` are sent as `$skip` and `$top`, and only when set.")
    if "Stream" in signature:
        notes.append(
            "Methods taking a `Stream` post multipart form data and send the stream as `files[0]`."
        )
    if notes:
        lines += [""] + [" ".join(notes)]
    lines.append("")
    return "\n".join(lines)


def build_index(groups: dict[str, list[Operation]]) -> str:
    total = sum(len(operations) for operations in groups.values())
    lines = [
        "# API reference",
        "",
        "`YouTrackClient` implements `IYouTrackApi` and exposes "
        f"**{total} operations across {len(groups)} resource groups**, one "
        "vertical slice per group under `src/YouTrack.DotNet/Features/<Group>/`. Each slice holds "
        "the group's `YouTrackClient` partial, its route constants and its `IYouTrackApi` members. "
        "Each method is named "
        "after its HTTP verb plus the path segments; a path parameter `{id}` becomes `ById`. "
        "The matching route template lives on `ApiEndpoints.<Group>`.",
        "",
        "| Group | Operations | Covers |",
        "| --- | --- | --- |",
    ]
    for group, operations in groups.items():
        lines.append(
            f"| [{group_title(group)}](API-{group}) | {len(operations)} | "
            f"`/{group_prefix(group)}` |"
        )
    lines += [
        "",
        "Every method takes an optional `Action<HttpRequestMessage>? configureRequest` hook and then "
        "an optional `CancellationToken`, answers an `ApiResponse` envelope carrying the body or an "
        "`ApiError` with its status code and headers, and sends through the shared `HttpClient`. A "
        "non-success status does not throw: the envelope carries "
        "[`ApiError`](Troubleshooting#reading-errors) and `IsSuccess` is false.",
        "",
    ]
    return "\n".join(lines)


def read_parameter_records(directory: Path) -> list[tuple[str, list[str]]]:
    """The `<Operation>Parameters` records and the members each one carries."""
    records = []
    for path in source_files(directory, "*Parameters.cs"):
        members = []
        for line in read_text(path).splitlines():
            member = MEMBER_RE.match(line)
            if member is not None:
                members.append(f"{member.group('name')}: {member.group('type')}")
        if members:
            records.append((path.stem, members))
    return records


def build_models_page(
    models: list[Model],
    records: list[tuple[str, list[str]]],
) -> str:
    lines = [
        "# Models",
        "",
        f"All **{len(models)}** schemas of the OpenAPI document are emitted as `public partial record` "
        "declarations in the `YouTrack.DotNet.Contracts` namespace, one file per type "
        "(`src/YouTrack.DotNet.Contracts/Models/<Domain>/<Name>.cs`), grouped into domain folders. "
        "Properties are `get; init;` — a required writable one also carries `required`, an optional "
        "one is nullable — and carry `[JsonPropertyName]`, "
        "so wire names such as `idReadable` or `$type` do not depend on a naming policy.",
        "",
        "Three spec features shape the output:",
        "",
        "* `allOf` with a single `$ref` becomes C# inheritance — the child class declares only "
        "its own properties, so inherited members are set through the base type.",
        "* A schema with a discriminator and descendants is marked "
        "[`[JsonPolymorphic]`](Polymorphism) with one `[JsonDerivedType]` per schema in the "
        "hierarchy, and its *own* `$type` property is dropped, because `System.Text.Json` owns "
        "that member.",
        "* `readOnly`, `writeOnly` and `enum` annotations are documented in `<remarks>`; they are "
        "not enforced at runtime, so a read-only property is still settable and simply ignored by "
        "the server, and a write-only one is still sent in a request and read from a response.",
        "",
        "`JsonElement?` appears where the spec leaves a property untyped, for example "
        "`ActivityItem.added`. `List<T>?` appears for arrays. A required reference property is "
        "non-nullable and initialized with `default!`; everything else is nullable.",
        "",
        "An operation that carries four or more query and header parameters takes one "
        "`public sealed record <Operation>Parameters` instead of a flat signature, written to "
        "`Models/Requests/` beside the inline request bodies. The record is a request type the "
        "caller fills in, not a schema of the document, so it is listed below the model table.",
        "",
        "| Model | Domain | Base class | Discriminator |",
        "| --- | --- | --- | --- |",
    ]
    for model in models:
        base_cell = f"`{model.base}`" if model.base else "—"
        discriminator = f"`$type` ({model.derived} subtypes)" if model.derived else "—"
        lines.append(f"| `{model.name}` | `{model.domain}` | {base_cell} | {discriminator} |")
    lines += [
        "",
        "Polymorphic roots are dispatched at read time and written back with their "
        "discriminator — see [Polymorphism](Polymorphism) for the mechanism and its caveats.",
        "",
    ]
    if records:
        lines += [
            "## Parameter records",
            "",
            "| Record | Members |",
            "| --- | --- |",
        ]
        for name, members in records:
            cells = "<br>".join(f"`{member}`" for member in members)
            lines.append(f"| `{name}` | {cells} |")
        lines.append("")
    return "\n".join(lines)


def build_sidebar(groups: dict[str, list[Operation]]) -> str:
    lines = [SIDEBAR_HEAD]
    for group in groups:
        lines.append(f"  * [{group_title(group)}](API-{group})")
    lines.append(SIDEBAR_TAIL)
    return "\n".join(lines) + "\n"


def build_pages(client: Path, contracts: Path) -> tuple[dict[str, str], dict[str, list[Operation]]]:
    features = client / "Features"
    models_directory = contracts / "Models"
    for directory in (features, models_directory):
        if not directory.is_dir():
            raise SystemExit(f"error: not a directory: {directory}")

    groups: dict[str, list[Operation]] = {}
    for path in source_files(features, "*Client.cs"):
        group = path.name[: -len("Client.cs")]
        groups[group] = read_operations(path)
    if not groups:
        raise SystemExit(f"error: no *Client.cs files under {features}")

    models = read_models(models_directory)
    if not models:
        raise SystemExit(f"error: no *.cs files under {models_directory}")
    records = read_parameter_records(models_directory)

    pages = {
        f"API-{group}.md": build_group_page(group, operations)
        for group, operations in groups.items()
    }
    pages["API-Reference.md"] = build_index(groups)
    pages["Models.md"] = build_models_page(models, records)
    pages["_Sidebar.md"] = build_sidebar(groups)
    return pages, groups


def normalise(text: str) -> str:
    return text.replace("\r\n", "\n")


def prune_orphans(output: Path, pages: dict[str, str]) -> list[str]:
    removed = []
    for path in sorted(output.glob("API-*.md")):
        if path.name not in pages:
            path.unlink()
            removed.append(path.name)
    return removed


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "client",
        nargs="?",
        type=Path,
        default=DEFAULT_CLIENT,
        help=f"generated client root (default: {DEFAULT_CLIENT})",
    )
    parser.add_argument(
        "--contracts",
        type=Path,
        default=DEFAULT_CONTRACTS,
        help=f"generated contracts root (default: {DEFAULT_CONTRACTS})",
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=DEFAULT_OUTPUT,
        help=f"wiki directory (default: {DEFAULT_OUTPUT})",
    )
    parser.add_argument("--check", action="store_true", help="verify without writing")
    args = parser.parse_args(argv)

    client: Path = args.client
    contracts: Path = args.contracts
    output: Path = args.output
    pages, groups = build_pages(client, contracts)

    if args.check:
        drift = []
        for name, content in sorted(pages.items()):
            path = output / name
            if not path.is_file():
                drift.append(f"missing: {name}")
            elif normalise(read_text(path)) != normalise(content):
                drift.append(f"stale:   {name}")
        for path in sorted(output.glob("API-*.md")):
            if path.name not in pages:
                drift.append(f"orphan:  {path.name}")
        if drift:
            print("\n".join(drift), file=sys.stderr)
            print(f"{len(drift)} reference page(s) out of date under {output}")
            return 1
        print(f"clean: {len(pages)} reference page(s) match {client} and {contracts}")
        return 0

    output.mkdir(parents=True, exist_ok=True)
    removed = prune_orphans(output, pages)
    changed = 0
    for name, content in sorted(pages.items()):
        path = output / name
        if path.is_file() and normalise(read_text(path)) == normalise(content):
            continue
        path.write_bytes(content.encode("utf-8"))
        changed += 1

    operations = sum(len(operations) for operations in groups.values())
    print(
        f"wrote {changed} of {len(pages)} page(s) under {output} "
        f"({operations} operations in {len(groups)} groups)"
    )
    for name in removed:
        print(f"removed orphan: {name}")
    return 0


if __name__ == "__main__":
    sys.exit(main())