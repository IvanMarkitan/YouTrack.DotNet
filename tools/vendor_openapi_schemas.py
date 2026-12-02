"""Download the official OpenAPI JSON Schemas used by the generator's conformance check.

The 3.0 schema is published as JSON Schema draft-04. JsonSchema.Net speaks draft 2020-12,
so the download is converted in place:

* ``$schema`` becomes the 2020-12 dialect;
* the draft-04 ``id`` becomes ``$id``;
* ``exclusiveMinimum: true`` beside ``minimum: 0`` (inside the Schema Object's ``multipleOf``)
  becomes the numeric ``exclusiveMinimum: 0``.

``definitions`` stays as written: ``$ref`` pointers resolve through it in every draft, and
renaming it would also rename the Schema Object's own ``definitions`` field.

Usage:
    python tools/vendor_openapi_schemas.py [--check]
"""

from __future__ import annotations

import argparse
import json
import sys
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DESTINATION = ROOT / "tools" / "YouTrack.DotNet.Generator.Core" / "Schemas"

SOURCES = {
    "3.0": "https://spec.openapis.org/oas/3.0/schema/2024-10-18",
    "3.1": "https://spec.openapis.org/oas/3.1/schema/2022-10-07",
    "3.2": "https://spec.openapis.org/oas/3.2/schema/2025-09-17",
}


def convert_30(document: dict) -> dict:
    document = dict(document)
    document["$schema"] = "https://json-schema.org/draft/2020-12/schema"
    if "id" in document:
        document["$id"] = document.pop("id")

    multiple_of = document["definitions"]["Schema"]["properties"]["multipleOf"]
    multiple_of.pop("minimum", None)
    multiple_of["exclusiveMinimum"] = 0
    return document


def render(document: dict) -> str:
    return json.dumps(document, indent=2, ensure_ascii=False) + "\n"


def download(url: str) -> dict:
    request = urllib.request.Request(url, headers={"User-Agent": "YouTrack.DotNet.Generator"})
    with urllib.request.urlopen(request, timeout=60) as response:
        return json.loads(response.read().decode("utf-8-sig"))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="verify the vendored files without writing")
    arguments = parser.parse_args()

    stale = 0
    for minor, url in SOURCES.items():
        document = download(url)
        if minor == "3.0":
            document = convert_30(document)
        text = render(document)

        target = DESTINATION / f"openapi-{minor}.json"
        if arguments.check:
            current = (
                target.read_text(encoding="utf-8").replace("\r\n", "\n")
                if target.exists()
                else None
            )
            if current != text:
                print(f"stale: {target.relative_to(ROOT)} (source {url})")
                stale += 1
            continue

        DESTINATION.mkdir(parents=True, exist_ok=True)
        target.write_text(text, encoding="utf-8", newline="\n")
        print(f"wrote {target.relative_to(ROOT)} from {url}")

    return 1 if stale else 0


if __name__ == "__main__":
    sys.exit(main())