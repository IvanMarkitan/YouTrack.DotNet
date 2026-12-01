#!/usr/bin/env python3
"""Normalize a YouTrack OpenAPI export before generating a client with Kiota.

Fixes applied:

1. Credentials are scrubbed from every ``security`` requirement. YouTrack's
   export embeds the real permanent token in the global requirement, which
   leaks the credential and pins the spec to one account.
2. The discriminator property (``$type``) is added to ``required`` for every
   schema that declares a discriminator. Without it Kiota rejects all 104
   discriminators and drops polymorphic inheritance, which strands every
   subtype schema (CommentActivityItem, BuildProjectCustomField, ...).
3. ``$ref`` values carrying sibling keywords are wrapped in ``allOf``.
   OpenAPI 3.0 ignores siblings of ``$ref``, so patterns such as
   ``{"$ref": ..., "nullable": true}`` silently lost nullability.

Usage:
    python tools/patch_openapi.py YouTrack.json              # writes YouTrack.patched.json
    python tools/patch_openapi.py YouTrack.json --in-place   # rewrites YouTrack.json
    python tools/patch_openapi.py YouTrack.json --check      # verify only, no writes

The script is idempotent: a second run reports zero changes.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sys
import tempfile
from collections import Counter

METHODS = {"get", "put", "post", "delete", "patch", "head", "options", "trace"}
SCHEMA_REF_PREFIX = "#/components/schemas/"
CREDENTIAL_PATTERN = re.compile(r"^perm-|=")


# --------------------------------------------------------------------------- #
# transformations
# --------------------------------------------------------------------------- #


def looks_like_credential(value: str) -> bool:
    return bool(CREDENTIAL_PATTERN.search(value))


def scrub_security(doc: dict, stats: Counter) -> None:
    """Drop credentials from security requirements, keeping the scheme names."""

    def normalize(requirement: dict, where: str) -> None:
        for scheme, values in list(requirement.items()):
            if not isinstance(values, list):
                stats["security_fixed"] += 1
                requirement[scheme] = []
                continue
            kept = [v for v in values if isinstance(v, str) and not looks_like_credential(v)]
            if len(kept) != len(values):
                stats["credentials_removed"] += len(values) - len(kept)
                stats["security_fixed"] += 1
                print(f"  scrubbed credential from security requirement at {where}")
            requirement[scheme] = kept

    def walk(node, where: str) -> None:
        if isinstance(node, dict):
            for key, value in node.items():
                if key == "security" and isinstance(value, list):
                    for index, requirement in enumerate(value):
                        if isinstance(requirement, dict):
                            normalize(requirement, f"{where}/security[{index}]")
                else:
                    walk(value, f"{where}/{key}")
        elif isinstance(node, list):
            for index, item in enumerate(node):
                walk(item, f"{where}[{index}]")

    walk(doc, "")


def fix_discriminators(doc: dict, stats: Counter, warnings: list[str]) -> None:
    for name, schema in doc.get("components", {}).get("schemas", {}).items():
        discriminator = schema.get("discriminator")
        if not isinstance(discriminator, dict):
            continue
        prop = discriminator.get("propertyName")
        if not prop:
            warnings.append(f"{name}: discriminator has no propertyName")
            continue

        properties = schema.setdefault("properties", {})
        if prop not in properties:
            properties[prop] = {"type": "string"}
            warnings.append(f"{name}: added missing discriminator property '{prop}'")

        required = schema.get("required")
        if required is None:
            schema["required"] = [prop]
            stats["discriminators_fixed"] += 1
        elif isinstance(required, list) and prop not in required:
            required.append(prop)
            stats["discriminators_fixed"] += 1


def wrap_ref_siblings(node, path: str, stats: Counter, warnings: list[str], drop_readonly: bool = False):
    """Bottom-up rewrite of {$ref, ...siblings} into {allOf: [{$ref}], ...siblings}."""

    if isinstance(node, dict):
        for key in list(node):
            node[key] = wrap_ref_siblings(node[key], f"{path}/{key}", stats, warnings, drop_readonly)

        ref = node.get("$ref")
        if ref is None or len(node) == 1:
            return node
        if not (isinstance(ref, str) and ref.startswith(SCHEMA_REF_PREFIX)):
            warnings.append(f"{path}: left non-schema $ref with siblings untouched")
            return node

        siblings = {key: value for key, value in node.items() if key != "$ref"}
        if drop_readonly and siblings.pop("readOnly", False):
            stats["readonly_dropped"] += 1
        existing = siblings.pop("allOf", None)
        entries = [{"$ref": ref}]
        if isinstance(existing, list):
            entries.extend(existing)
        elif existing is not None:
            siblings["allOf"] = existing
            warnings.append(f"{path}: non-array allOf kept as sibling")
        node.clear()
        node["allOf"] = entries
        node.update(siblings)
        stats["ref_siblings_wrapped"] += 1
        return node

    if isinstance(node, list):
        for index, item in enumerate(node):
            node[index] = wrap_ref_siblings(item, f"{path}[{index}]", stats, warnings)

    return node


# --------------------------------------------------------------------------- #
# verification
# --------------------------------------------------------------------------- #


def collect_refs(node, found: set[str]) -> None:
    if isinstance(node, dict):
        ref = node.get("$ref")
        if isinstance(ref, str):
            found.add(ref)
        for value in node.values():
            collect_refs(value, found)
    elif isinstance(node, list):
        for item in node:
            collect_refs(item, found)


def ref_sibling_paths(node, path: str, found: list[str], only_schemas: bool) -> None:
    if isinstance(node, dict):
        ref = node.get("$ref")
        if isinstance(ref, str) and len(node) > 1:
            if not only_schemas or ref.startswith(SCHEMA_REF_PREFIX):
                found.append(path)
        for key, value in node.items():
            ref_sibling_paths(value, f"{path}/{key}", found, only_schemas)
    elif isinstance(node, list):
        for index, item in enumerate(node):
            ref_sibling_paths(item, f"{path}[{index}]", found, only_schemas)


def credential_paths(node, where: str, found: list[str]) -> None:
    if isinstance(node, dict):
        for key, value in node.items():
            if key == "security" and isinstance(value, list):
                for req in value:
                    if not isinstance(req, dict):
                        continue
                    for scheme, scopes in req.items():
                        for scope in scopes if isinstance(scopes, list) else []:
                            if isinstance(scope, str) and looks_like_credential(scope):
                                found.append(f"{where}/security -> {scheme}")
            else:
                credential_paths(value, f"{where}/{key}", found)
    elif isinstance(node, list):
        for index, item in enumerate(node):
            credential_paths(item, f"{where}[{index}]", found)


def verify(doc: dict, source: str) -> int:
    problems: list[str] = []
    schemas = doc.get("components", {}).get("schemas", {})

    credentials: list[str] = []
    credential_paths(doc, "", credentials)
    problems.extend(f"credential still present at {where}" for where in credentials)

    for name, schema in schemas.items():
        prop = (schema.get("discriminator") or {}).get("propertyName")
        if prop and prop not in (schema.get("required") or []):
            problems.append(f"{name}: '{prop}' missing from required")

    unwrapped: list[str] = []
    ref_sibling_paths(doc, "", unwrapped, only_schemas=True)
    problems.extend(f"$ref with siblings at {where}" for where in unwrapped)

    refs: set[str] = set()
    collect_refs(doc, refs)
    for ref in refs:
        if ref.startswith("#/components/") and ref.split("/")[-1] not in schemas:
            problems.append(f"unresolved $ref: {ref}")

    # Subtypes are only reachable through discriminator mappings, never a $ref.
    mapped: set[str] = set()
    for schema in schemas.values():
        for target in (schema.get("discriminator") or {}).get("mapping", {}).values():
            mapped.add(target)

    reachable = refs | mapped
    operations = sum(1 for item in doc.get("paths", {}).values() for method in item if method in METHODS)
    unused = [name for name in schemas if SCHEMA_REF_PREFIX + name not in reachable]

    print(f"file:                {source}")
    print(f"paths:               {len(doc.get('paths', {}))}")
    print(f"operations:          {operations}")
    print(f"schemas:             {len(schemas)}")
    print(f"unreferenced:        {len(unused)}")
    if unused:
        print(f"  e.g. {', '.join(unused[:5])}")
    print(f"problems:            {len(problems)}")
    for problem in problems:
        print(f"  FAIL {problem}")

    return 1 if problems else 0


# --------------------------------------------------------------------------- #
# io
# --------------------------------------------------------------------------- #


def read_spec(path: str) -> tuple[dict, bool]:
    # utf-8-sig drops the BOM a fresh server export starts with; newline=""
    # keeps the original line endings so CRLF files stay CRLF.
    with open(path, encoding="utf-8-sig", newline="") as stream:
        raw = stream.read()
    return json.loads(raw), "\r\n" in raw


def render(doc: dict, crlf: bool) -> str:
    text = json.dumps(doc, indent=2, ensure_ascii=False) + "\n"
    return text.replace("\n", "\r\n") if crlf else text


def write_atomic(path: str, text: str) -> None:
    directory = os.path.dirname(os.path.abspath(path)) or "."
    handle, temp_path = tempfile.mkstemp(dir=directory, suffix=".tmp", text=True)
    try:
        with os.fdopen(handle, "w", encoding="utf-8", newline="") as stream:
            stream.write(text)
        os.replace(temp_path, path)
    except BaseException:
        if os.path.exists(temp_path):
            os.unlink(temp_path)
        raise


def default_output(path: str) -> str:
    stem, extension = os.path.splitext(path)
    return f"{stem}.patched{extension or '.json'}"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("spec", help="OpenAPI document to patch")
    parser.add_argument("--out", help="output path (default: <spec>.patched.json)")
    parser.add_argument("--in-place", action="store_true", help="overwrite the input file")
    parser.add_argument("--check", action="store_true", help="verify without writing")
    parser.add_argument("--crlf", action="store_true", help="force CRLF line endings")
    parser.add_argument(
        "--drop-readonly",
        action="store_true",
        help="discard readOnly flags instead of restoring them (keeps properties writable)",
    )
    args = parser.parse_args(argv)

    doc, crlf = read_spec(args.spec)
    crlf = crlf or args.crlf

    if args.check:
        return verify(doc, args.spec)

    stats = Counter()
    warnings: list[str] = []

    print(f"patching {args.spec}")
    scrub_security(doc, stats)
    fix_discriminators(doc, stats, warnings)
    wrap_ref_siblings(doc, "", stats, warnings, args.drop_readonly)

    print(f"  security requirements normalized: {stats['security_fixed']}")
    print(f"  credentials removed:              {stats['credentials_removed']}")
    print(f"  discriminators fixed:             {stats['discriminators_fixed']}")
    print(f"  $ref siblings wrapped:            {stats['ref_siblings_wrapped']}")
    if args.drop_readonly:
        print(f"  readOnly flags dropped:           {stats['readonly_dropped']}")
    for warning in warnings:
        print(f"  warning: {warning}")

    if args.in_place:
        destination = args.spec
    else:
        destination = args.out or default_output(args.spec)
        if os.path.abspath(destination) == os.path.abspath(args.spec):
            parser.error("refusing to overwrite input without --in-place")

    write_atomic(destination, render(doc, crlf))
    print(f"wrote {destination}\n")

    return verify(doc, destination)


if __name__ == "__main__":
    sys.exit(main())