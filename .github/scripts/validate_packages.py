"""Static checks for every UPM package under Packages/. No Unity needed.

Run from the repo root:

    python3 .github/scripts/validate_packages.py [--root DIR] [--config FILE] [--release-tag vX.Y.Z]

Every finding has a check id. The ids in CONFIGURABLE_CHECKS get their level ("warn" or "fail")
from .github/couchcat-checks.json: a warning is annotated and never fails the run. The other ids
are always errors. Exit code 1 when there is at least one "fail" finding.

Other code can call run(root, config) and get the findings back as a list.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import sys
from dataclasses import dataclass
from pathlib import Path

DEFAULT_ROOT = Path(__file__).resolve().parents[2]
MIRROR_PACKAGE = "com.couchcat.net.mirror"
REQUIRED_FIELDS = ("name", "version", "unity", "displayName")

# Checks whose level comes from the config file. Everything else is always "fail".
CONFIGURABLE_CHECKS = (
    "R1-cycles",
    "R2-tiers",
    "R3-asmdef-deps",
    "R4-third-party",
    "internals-visible-to",
    "unguarded-invoke",
    "determinism",
    "find",
    "playmode-tests",
    "doc-links",
    "lockstep",
    "changelog",
    "unity-version",
    "pr-size",
)
LEVELS = ("warn", "fail")


@dataclass
class Finding:
    check: str
    path: str
    line: int | None
    msg: str
    level: str  # "warn" or "fail"


class Context:
    def __init__(self, root: Path, config: dict, unity_mm: str | None, release_tag: str | None):
        self.root = root
        self.config = config
        self.unity_mm = unity_mm
        self.release_tag = release_tag
        self.findings: list[Finding] = []

    def level(self, check: str) -> str:
        return self.config.get("levels", {}).get(check, "fail")

    def rel(self, path: Path) -> str:
        try:
            return path.relative_to(self.root).as_posix()
        except ValueError:
            return path.as_posix()

    def add(self, check: str, path: Path | str, msg: str, line: int | None = None) -> None:
        level = self.level(check) if check in CONFIGURABLE_CHECKS else "fail"
        rel = path if isinstance(path, str) else self.rel(path)
        self.findings.append(Finding(check, rel, line, msg, level))

    def load_json(self, path: Path, check: str = "manifest"):
        try:
            return json.loads(path.read_text(encoding="utf-8-sig"))
        except (OSError, json.JSONDecodeError) as e:
            self.add(check, path, f"invalid JSON ({e})")
            return None


# ---------------------------------------------------------------------------
# Config
# ---------------------------------------------------------------------------

def load_config(path: Path) -> tuple[dict, list[str]]:
    """Returns the config and a list of problems found in it."""
    if not path.is_file():
        return {"levels": {c: "fail" for c in CONFIGURABLE_CHECKS}}, []
    try:
        config = json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, json.JSONDecodeError) as e:
        return {"levels": {c: "fail" for c in CONFIGURABLE_CHECKS}}, [f"invalid JSON ({e})"]
    problems = []
    levels = config.get("levels")
    if not isinstance(levels, dict):
        problems.append("'levels' must be an object")
        levels = {}
    for check, level in levels.items():
        if check not in CONFIGURABLE_CHECKS:
            problems.append(f"unknown check id '{check}'")
        elif level not in LEVELS:
            problems.append(f"level of '{check}' must be 'warn' or 'fail', not {level!r}")
    for check in CONFIGURABLE_CHECKS:
        if check not in levels:
            problems.append(f"missing check id '{check}'")
    sources = config.get("timeSourcePackages", [])
    if not isinstance(sources, list) or not all(isinstance(s, str) for s in sources):
        problems.append("'timeSourcePackages' must be a list of package names")
    config.setdefault("levels", {})
    return config, problems


def unity_major_minor(root: Path) -> str | None:
    ci = root / ".github" / "workflows" / "ci.yml"
    if not ci.is_file():
        return None
    m = re.search(r"^\s*UNITY_VERSION:\s*(\d+\.\d+)\.", ci.read_text(encoding="utf-8"), re.M)
    return m.group(1) if m else None


# ---------------------------------------------------------------------------
# Existing per-package checks (always errors)
# ---------------------------------------------------------------------------

def unity_ignores(path: Path, pkg: Path) -> bool:
    # Unity skips hidden entries and folders ending in "~" (Documentation~, Samples~).
    for part in path.relative_to(pkg).parts:
        if part.startswith(".") or part.endswith("~"):
            return True
    return False


def check_package(ctx: Context, pkg: Path, local_names: set[str]) -> None:
    manifest_path = pkg / "package.json"
    if not manifest_path.is_file():
        ctx.add("manifest", pkg, "missing package.json")
        return
    manifest = ctx.load_json(manifest_path)
    if manifest is None:
        return

    for field in REQUIRED_FIELDS:
        if not manifest.get(field):
            ctx.add("manifest", manifest_path, f"missing '{field}'")
    if manifest.get("name") != pkg.name:
        ctx.add("manifest", manifest_path, f"name '{manifest.get('name')}' must match folder '{pkg.name}'")

    for dep in manifest.get("dependencies", {}):
        if dep.startswith("com.couchcat.") and dep not in local_names:
            ctx.add("manifest", manifest_path, f"depends on '{dep}', which is not in this repo")

    # Every asset needs a .meta: git-installed packages are read-only, so Unity can't create them.
    for path in sorted(pkg.rglob("*")):
        if path.suffix == ".meta" or unity_ignores(path, pkg):
            continue
        if not path.with_name(path.name + ".meta").exists():
            ctx.add("meta", path, "missing .meta file")

    for meta in sorted(pkg.rglob("*.meta")):
        if unity_ignores(meta, pkg):
            continue
        if not meta.with_name(meta.name[: -len(".meta")]).exists():
            ctx.add("meta", meta, "orphaned .meta file")

    for asmdef_path in sorted(pkg.rglob("*.asmdef")):
        asmdef = ctx.load_json(asmdef_path)
        if asmdef is None:
            continue
        if pkg.name != MIRROR_PACKAGE:
            for ref in asmdef.get("references", []):
                if ref == "Mirror" or ref.startswith("Mirror."):
                    ctx.add("R4-third-party", asmdef_path,
                            f"references '{ref}'; only {MIRROR_PACKAGE} may depend on Mirror")


# ---------------------------------------------------------------------------
# Running and reporting
# ---------------------------------------------------------------------------

def run(root: Path, config: dict | None = None, unity_mm: str | None = None,
        release_tag: str | None = None) -> list[Finding]:
    """Runs every check on the repo at root and returns the findings."""
    root = Path(root)
    if config is None:
        config, problems = load_config(root / ".github" / "couchcat-checks.json")
    else:
        problems = []
    ctx = Context(root, config, unity_mm, release_tag)
    for problem in problems:
        ctx.add("config", ".github/couchcat-checks.json", problem)

    packages_dir = root / "Packages"
    if not packages_dir.is_dir():
        return ctx.findings
    packages = sorted(p for p in packages_dir.iterdir() if p.is_dir())
    names = {p.name for p in packages}
    for pkg in packages:
        check_package(ctx, pkg, names)
    return ctx.findings


def escape_data(text: str) -> str:
    return text.replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")


def escape_property(text: str) -> str:
    return escape_data(text).replace(":", "%3A").replace(",", "%2C")


def annotations(findings: list[Finding]) -> list[str]:
    """GitHub allows 10 annotations of each kind per step, so warnings are grouped per file."""
    lines = []
    grouped: dict[tuple[str, str], list[Finding]] = {}
    for f in findings:
        if f.level == "fail":
            props = f"file={escape_property(f.path)}"
            if f.line:
                props += f",line={f.line}"
            lines.append(f"::error {props},title={escape_property('[' + f.check + ']')}::{escape_data(f.msg)}")
        else:
            grouped.setdefault((f.check, f.path), []).append(f)
    for (check, path), group in grouped.items():
        first = group[0]
        props = f"file={escape_property(path)}"
        if first.line:
            props += f",line={first.line}"
        if len(group) == 1:
            msg = first.msg
        else:
            where = ", ".join(str(f.line) for f in group if f.line)
            msg = f"{len(group)} findings" + (f" (lines {where})" if where else "") + f": {first.msg}"
        lines.append(f"::warning {props},title={escape_property('[' + check + ']')}::{escape_data(msg)}")
    return lines


def format_finding(f: Finding) -> str:
    where = f"{f.path}:{f.line}" if f.line else f.path
    return f"{f.level.upper():4} [{f.check}] {where}: {f.msg}"


def write_summary(findings: list[Finding]) -> None:
    target = os.environ.get("GITHUB_STEP_SUMMARY")
    if not target or not findings:
        return
    rows = ["### Package checks", "", "| Level | Check | Where | Message |", "|---|---|---|---|"]
    for f in findings:
        where = f"{f.path}:{f.line}" if f.line else f.path
        msg = f.msg.replace("|", "\\|").replace("\n", " ")
        rows.append(f"| {f.level} | {f.check} | `{where}` | {msg} |")
    with open(target, "a", encoding="utf-8") as out:
        out.write("\n".join(rows) + "\n")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT)
    parser.add_argument("--config", type=Path, default=None)
    parser.add_argument("--release-tag", default=None)
    args = parser.parse_args(argv)

    root = args.root.resolve()
    if not (root / "Packages").is_dir():
        print("No Packages/ folder yet, nothing to validate.")
        return 0
    config_path = args.config or root / ".github" / "couchcat-checks.json"
    config, problems = load_config(config_path)
    findings = run(root, config, unity_major_minor(root), args.release_tag)
    for problem in problems:
        findings.insert(0, Finding("config", config_path.name, None, problem, "fail"))

    for f in findings:
        print(format_finding(f))
    for line in annotations(findings):
        print(line)
    write_summary(findings)

    fails = sum(1 for f in findings if f.level == "fail")
    warns = len(findings) - fails
    count = len(list((root / "Packages").glob("*/package.json")))
    print(f"\nChecked {count} package(s): {fails} error(s), {warns} warning(s).")
    return 1 if fails else 0


if __name__ == "__main__":
    sys.exit(main())
