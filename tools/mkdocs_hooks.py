"""Rewrite GitHub-wiki links for the MkDocs build.

The pages under ``docs/wiki`` are published as a GitHub wiki, where a link such as
``[Cookbook](Cookbook)`` resolves without an extension. MkDocs only resolves links to
files that exist, so this hook turns every such target into ``Cookbook.md`` before
Markdown is rendered. Links that already carry an extension, point at a URL, or point at
an anchor are left untouched, and so are targets with no matching page (MkDocs then
reports them as broken, which is what we want).
"""

from __future__ import annotations

import posixpath
import re

LINK = re.compile(
    r"(?<!!)\[(?P<text>(?:[^\[\]]|\[[^\[\]]*\])*)\]\((?P<target>[^)\s]+)\)"
)


def on_page_markdown(markdown: str, **kwargs: object) -> str:
    files = kwargs["files"]

    def replace(match: re.Match[str]) -> str:
        target = match.group("target")
        if target.startswith(("http://", "https://", "mailto:", "#", "/")):
            return match.group(0)

        path, separator, anchor = target.partition("#")
        if not path or "." in posixpath.basename(path):
            return match.group(0)

        candidate = f"{path}.md"
        if files.get_file_from_path(candidate) is None:
            return match.group(0)

        suffix = f"#{anchor}" if separator else ""
        return f"[{match.group('text')}]({candidate}{suffix})"

    return LINK.sub(replace, markdown)