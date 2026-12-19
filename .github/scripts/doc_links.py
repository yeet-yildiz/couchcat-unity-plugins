"""Checks relative links in the repo's Markdown files: the target exists, and so does its #anchor.

Links to https://github.com/yeet-yildiz/couchcat-unity-plugins/(blob|tree)/main/<path> are checked
as repo paths too, because docs written for game repos need absolute links. Other URLs are skipped.
"""
from __future__ import annotations

import re
from pathlib import Path
from urllib.parse import unquote

REPO_URL = re.compile(r"^https://github\.com/yeet-yildiz/couchcat-unity-plugins/(?:blob|tree)/main/(.*)$")
SKIP_DIRS = {".git", "Library", "Sandbox", "TestResults", "artifacts", "node_modules"}
# The destination of every inline link or image: `](target "title")`. Matching from the `](` means a
# linked image, [![badge](img.svg)](target.md), yields both img.svg and target.md.
TITLE = r"""(?:\s+(?:"[^"]*"|'[^']*'|\([^)]*\)))?"""
INLINE = re.compile(r"(?<!\\)\]\(\s*<?([^)\s>]+)>?" + TITLE + r"\s*\)")
SETEXT_UNDERLINE = re.compile(r"^ {0,3}(?:=+|-+)[ \t]*$")
DEFINITION = re.compile(r"^\s{0,3}\[[^\]]+\]:\s*<?([^\s>]+)>?", re.M)
HEADING = re.compile(r"^ {0,3}#{1,6}[ \t]+(.+?)[ \t]*#*[ \t]*$", re.M)
LINE_ANCHOR = re.compile(r"^L\d+(?:C\d+)?(?:-L\d+(?:C\d+)?)?$")
EXPLICIT = re.compile(r'<a\s[^>]*(?:name|id)="([^"]+)"', re.I)


def find_md(root: Path, exclude: list[str]) -> list[Path]:
    excluded = [(root / e).resolve() for e in exclude]
    found = []
    for path in sorted(root.rglob("*.md")):
        rel = path.relative_to(root)
        if any(part in SKIP_DIRS or part.startswith("CIProject") for part in rel.parts):
            continue
        resolved = path.resolve()
        if any(resolved == e or e in resolved.parents for e in excluded):
            continue
        found.append(path)
    return found


def blank_code(text: str, inline: bool = True) -> str:
    """Blanks fenced code blocks (and inline code spans when inline), keeping the line count."""
    out = []
    fence = None
    for line in text.split("\n"):
        stripped = line.lstrip()
        if fence:
            if stripped.startswith(fence):
                fence = None
            out.append("")
        elif stripped.startswith("```") or stripped.startswith("~~~"):
            fence = stripped[:3]
            out.append("")
        else:
            out.append(re.sub(r"`[^`\n]*`", lambda m: " " * len(m.group(0)), line) if inline else line)
    return "\n".join(out)


def blank_comments(text: str) -> str:
    """Blanks <!-- ... --> (GitHub doesn't render links in them), keeping the line count."""
    return re.sub(r"<!--.*?-->", lambda m: re.sub(r"[^\n]", " ", m.group(0)), text, flags=re.S)


def extract_links(text: str) -> list[tuple[int, str]]:
    text = blank_comments(blank_code(text))
    links = []
    for pattern in (INLINE, DEFINITION):
        for m in pattern.finditer(text):
            links.append((text.count("\n", 0, m.start()) + 1, m.group(1)))
    return sorted(links)


def slug(heading: str) -> str:
    """GitHub's anchor for a heading (before the -1, -2 suffix for duplicates)."""
    heading = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", heading)
    heading = heading.replace("`", "").lower()
    heading = re.sub(r"[^\w\- ]", "", heading)
    return heading.replace(" ", "-")


def anchors(text: str) -> set[str]:
    text = blank_code(text, inline=False)  # backticks in a heading are part of its text
    seen: dict[str, int] = {}
    found = set()
    for m in HEADING.finditer(text):
        base = slug(m.group(1))
        count = seen.get(base, 0)
        seen[base] = count + 1
        found.add(base if count == 0 else f"{base}-{count}")
    for heading in setext_headings(text):
        base = slug(heading)
        count = seen.get(base, 0)
        seen[base] = count + 1
        found.add(base if count == 0 else f"{base}-{count}")
    found.update(EXPLICIT.findall(text))
    return found


def setext_headings(text: str) -> list[str]:
    """Texts of `Title` + `=====` / `-----` headings. Generous: an extra anchor never fails a link."""
    found = []
    paragraph: list[str] = []
    for line in text.split("\n"):
        if not line.strip():
            paragraph = []
        elif SETEXT_UNDERLINE.match(line) and paragraph:
            found.append(" ".join(paragraph))
            paragraph = []
        elif HEADING.match(line):
            paragraph = []
        else:
            paragraph.append(line.strip())
    return found


def check(root: Path, exclude: list[str] | None = None) -> list[tuple[Path, int, str]]:
    """Returns (file, line, message) for each broken link."""
    root = Path(root).resolve()
    problems = []
    anchor_cache: dict[Path, set[str]] = {}

    def anchors_of(path: Path) -> set[str]:
        if path not in anchor_cache:
            anchor_cache[path] = anchors(path.read_text(encoding="utf-8-sig"))
        return anchor_cache[path]

    for md in find_md(root, exclude or []):
        text = md.read_text(encoding="utf-8-sig")
        for line, target in extract_links(text):
            repo = REPO_URL.match(target)
            if repo:
                base, target = root, repo.group(1)
            elif re.match(r"^[A-Za-z][A-Za-z0-9+.-]*:", target) or target.startswith("//"):
                continue
            else:
                base = root if target.startswith("/") else md.parent
            path_part, _, fragment = target.partition("#")
            path_part = unquote(path_part.split("?", 1)[0])  # ?plain=1 and friends are not part of the path
            if path_part == "":
                dest = md
            else:
                dest = (base / path_part.lstrip("/")).resolve()
                if not dest.exists():
                    problems.append((md, line, f"link target '{target}' does not exist"))
                    continue
            if fragment and LINE_ANCHOR.match(fragment):
                continue  # #L10 or #L3-L9: GitHub's line links, not headings
            if fragment and dest.suffix == ".md" and dest.is_file():
                if unquote(fragment).lower() not in {a.lower() for a in anchors_of(dest)}:
                    problems.append((md, line, f"'{dest.name}' has no heading for anchor '#{fragment}'"))
    return problems
