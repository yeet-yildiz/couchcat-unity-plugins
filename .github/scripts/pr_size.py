"""Reports how big a pull request is, and warns above the limit in .github/couchcat-checks.json.

Usage: python3 .github/scripts/pr_size.py --base HEAD^1 --head HEAD

Counts ADDED lines from `git diff --numstat`, in four classes:
  runtime  files under Packages/<pkg>/ outside Tests/, except .meta and Markdown
  docs     any *.md file
  tests    Packages/<pkg>/Tests/**
  other    everything else (.github, scripts, config)
Only runtime + docs count towards the limit. Tests are reported, not counted.

The warning is printed as a workflow command, so the runner annotates the run itself and no
write token is needed (this also works for pull requests from forks).
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def classify(path: str) -> str | None:
    """Returns runtime, docs, tests or other. None means the file is ignored (.meta)."""
    if path.endswith(".meta"):
        return None
    parts = path.split("/")
    if parts[0] == "Packages" and len(parts) > 2 and "Tests" in parts[2:3]:
        return "tests"
    if path.endswith(".md"):
        return "docs"
    if parts[0] == "Packages" and len(parts) > 2:
        return "runtime"
    return "other"


def numstat(base: str, head: str, cwd: Path) -> list[tuple[str, int, int]]:
    out = subprocess.run(["git", "diff", "--numstat", "--no-renames", base, head], cwd=cwd,
                         capture_output=True, text=True, encoding="utf-8", check=True).stdout
    rows = []
    for line in out.splitlines():
        added, deleted, path = line.split("\t", 2)
        if added == "-":  # binary
            continue
        rows.append((path, int(added), int(deleted)))
    return rows


def totals(rows: list[tuple[str, int, int]]) -> dict[str, list[int]]:
    result = {"runtime": [0, 0], "docs": [0, 0], "tests": [0, 0], "other": [0, 0]}
    for path, added, deleted in rows:
        kind = classify(path)
        if kind:
            result[kind][0] += added
            result[kind][1] += deleted
    return result


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--base", required=True)
    parser.add_argument("--head", default="HEAD")
    parser.add_argument("--root", type=Path, default=ROOT)
    args = parser.parse_args(argv)

    config = {}
    config_path = args.root / ".github" / "couchcat-checks.json"
    if config_path.is_file():
        config = json.loads(config_path.read_text(encoding="utf-8-sig"))
    if not isinstance(config, dict):
        config = {}
    section = config.get("prSize") if isinstance(config.get("prSize"), dict) else {}
    levels = config.get("levels") if isinstance(config.get("levels"), dict) else {}
    limit = section.get("limit", 600)
    level = levels.get("pr-size", "warn")

    result = totals(numstat(args.base, args.head, args.root))
    counted = result["runtime"][0] + result["docs"][0]
    table = ["| Class | Added | Deleted |", "|---|---|---|"]
    for kind in ("runtime", "docs", "tests", "other"):
        table.append(f"| {kind} | {result[kind][0]} | {result[kind][1]} |")
    summary = "\n".join(table) + f"\n\nRuntime + docs added: **{counted}** (limit {limit}). Tests are not counted."
    print(summary)
    target = os.environ.get("GITHUB_STEP_SUMMARY")
    if target:
        with open(target, "a", encoding="utf-8") as out:
            out.write("### PR size\n\n" + summary + "\n")

    if counted <= limit:
        return 0
    message = (f"This PR adds {counted} runtime + docs lines (limit {limit}). "
               "Consider splitting it: smaller PRs get better reviews.")
    command = "error" if level == "fail" else "warning"
    print(f"::{command} title=PR size::{message}")
    return 1 if level == "fail" else 0


if __name__ == "__main__":
    sys.exit(main())
