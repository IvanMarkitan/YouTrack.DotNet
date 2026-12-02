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
from pathlib import Path

from mkdocs.structure.files import File

SITE_ONLY_DIR = Path(__file__).resolve().parent.parent / "docs" / "samples"

LINK = re.compile(
    r"(?<!!)\[(?P<text>(?:[^\[\]]|\[[^\[\]]*\])*)\]\((?P<target>[^)\s]+)\)"
)

ROOT_REDIRECT = """<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>{title}</title>
<link rel="canonical" href="{target}">
<meta http-equiv="refresh" content="0; url={home}">
</head>
<body>
<p>Redirecting to <a href="{home}">Home</a>.</p>
</body>
</html>
"""


def on_files(files: object, config: object, **kwargs: object) -> object:
    """Mount the pages under ``docs/samples`` into the site.

    Only ``docs/wiki`` is copied to the GitHub wiki, so a page kept in
    ``docs/samples`` reaches the MkDocs site and can never appear there.
    """
    if not SITE_ONLY_DIR.is_dir():
        return files

    for source in sorted(SITE_ONLY_DIR.rglob("*.md")):
        path = source.relative_to(SITE_ONLY_DIR).as_posix()
        if files.get_file_from_path(path) is not None:
            continue

        files.append(File(path, str(SITE_ONLY_DIR), config.site_dir, config.use_directory_urls))

    return files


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


def on_post_build(config: object, **kwargs: object) -> None:
    """Give the site root an ``index.html``.

    The landing page is ``Home.md``, which MkDocs renders to ``Home/``, so without this
    file a request for the site root would 404. The redirect keeps ``Home.md`` as the one
    source for both the wiki and the site.
    """
    home = "Home/" if config.use_directory_urls else "Home.html"
    target = f"{config.site_url or '/'}{home}"
    Path(config.site_dir, "index.html").write_text(
        ROOT_REDIRECT.format(title=config.site_name, target=target, home=home),
        encoding="utf-8",
    )