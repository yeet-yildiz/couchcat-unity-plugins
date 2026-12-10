"""Static checks for every UPM package under Packages/. No Unity needed.

Run from the repo root: python3 .github/scripts/validate_packages.py
"""
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PACKAGES = ROOT / "Packages"
MIRROR_PACKAGE = "com.couchcat.net.mirror"
REQUIRED_FIELDS = ("name", "version", "unity", "displayName")

errors: list[str] = []


def err(path: Path, msg: str) -> None:
    errors.append(f"{path.relative_to(ROOT).as_posix()}: {msg}")


def load_json(path: Path):
    try:
        return json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, json.JSONDecodeError) as e:
        err(path, f"invalid JSON ({e})")
        return None


def unity_ignores(path: Path, pkg: Path) -> bool:
    # Unity skips hidden entries and folders ending in "~" (Documentation~, Samples~).
    for part in path.relative_to(pkg).parts:
        if part.startswith(".") or part.endswith("~"):
            return True
    return False


def check_package(pkg: Path, local_names: set[str]) -> None:
    manifest_path = pkg / "package.json"
    if not manifest_path.is_file():
        err(pkg, "missing package.json")
        return
    manifest = load_json(manifest_path)
    if manifest is None:
        return

    for field in REQUIRED_FIELDS:
        if not manifest.get(field):
            err(manifest_path, f"missing '{field}'")
    if manifest.get("name") != pkg.name:
        err(manifest_path, f"name '{manifest.get('name')}' must match folder '{pkg.name}'")

    for dep in manifest.get("dependencies", {}):
        if dep.startswith("com.couchcat.") and dep not in local_names:
            err(manifest_path, f"depends on '{dep}', which is not in this repo")

    # Every asset needs a .meta: git-installed packages are read-only, so Unity can't create them.
    for path in sorted(pkg.rglob("*")):
        if path.suffix == ".meta" or unity_ignores(path, pkg):
            continue
        if not path.with_name(path.name + ".meta").exists():
            err(path, "missing .meta file")

    for meta in sorted(pkg.rglob("*.meta")):
        if unity_ignores(meta, pkg):
            continue
        if not meta.with_name(meta.name[: -len(".meta")]).exists():
            err(meta, "orphaned .meta file")

    for asmdef_path in sorted(pkg.rglob("*.asmdef")):
        asmdef = load_json(asmdef_path)
        if asmdef is None:
            continue
        if pkg.name != MIRROR_PACKAGE:
            for ref in asmdef.get("references", []):
                if ref == "Mirror" or ref.startswith("Mirror."):
                    err(asmdef_path, f"references '{ref}'; only {MIRROR_PACKAGE} may depend on Mirror")


def main() -> int:
    if not PACKAGES.is_dir():
        print("No Packages/ folder yet, nothing to validate.")
        return 0
    packages = sorted(p for p in PACKAGES.iterdir() if p.is_dir())
    names = {p.name for p in packages}
    for pkg in packages:
        check_package(pkg, names)

    if errors:
        for e in errors:
            print(f"::error::{e}")
        print(f"\n{len(errors)} problem(s) found.")
        return 1
    print(f"Validated {len(packages)} package(s): {', '.join(sorted(names)) or 'none'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
