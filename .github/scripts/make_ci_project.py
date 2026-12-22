"""Generate a throwaway Unity project that references the packages in Packages/.

Usage:
    python3 .github/scripts/make_ci_project.py <project_dir> <unity_version> [--only <package>]
    python3 .github/scripts/make_ci_project.py --list

Every package is added with a file: path and marked testable, so its Tests/ run. With --only, the
project contains just that package and the in-repo packages it depends on, and only the named
package is testable. That proves the package compiles on its own (rule R5). --list prints the
package names as a JSON array, for a CI matrix.

The same layout works for a local Sandbox/ project.
"""
import argparse
import json
import os
import sys
from pathlib import Path

DEFAULT_ROOT = Path(__file__).resolve().parents[2]
TEST_FRAMEWORK = ("com.unity.test-framework", "1.6.0")


def read_packages(root):
    """Maps package name to its in-repo dependencies."""
    manifests = {}
    for path in sorted((root / "Packages").glob("*/package.json")):
        manifests[path.parent.name] = json.loads(path.read_text(encoding="utf-8-sig"))
    return {name: sorted(d for d in m.get("dependencies", {}) if d in manifests) for name, m in manifests.items()}


def closure(packages, start):
    """The package and everything it depends on, through in-repo dependencies."""
    seen, queue = set(), [start]
    while queue:
        name = queue.pop()
        if name not in seen:
            seen.add(name)
            queue.extend(packages[name])
    return sorted(seen)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("project_dir", nargs="?")
    parser.add_argument("unity_version", nargs="?")
    parser.add_argument("--only", metavar="PACKAGE")
    parser.add_argument("--list", action="store_true")
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT, help=argparse.SUPPRESS)
    args = parser.parse_args(argv)
    root = args.root.resolve()
    packages = read_packages(root)

    if args.list:
        print(json.dumps(sorted(packages), separators=(",", ":")))
        return 0
    if not args.project_dir or not args.unity_version:
        parser.print_usage()
        return 2
    if args.only and args.only not in packages:
        print(f"error: unknown package '{args.only}'. Known: {', '.join(sorted(packages)) or 'none'}")
        return 2

    names = closure(packages, args.only) if args.only else sorted(packages)
    testables = [args.only] if args.only else names
    project = (root / args.project_dir).resolve()
    if project == root:
        print("error: the project dir must be a folder inside this repo, not the repo root")
        return 2
    if root not in project.parents:
        print(f"error: {project} is outside this repo; refusing to overwrite its manifest")
        return 2
    if root / "Packages" in (project, *project.parents):
        print("error: the project dir can't be Packages/ or a folder inside it; that's where the packages live")
        return 2
    packages_dir = project / "Packages"
    packages_dir.mkdir(parents=True, exist_ok=True)

    deps = {TEST_FRAMEWORK[0]: TEST_FRAMEWORK[1]}
    for name in names:
        rel = os.path.relpath(root / "Packages" / name, packages_dir)
        deps[name] = "file:" + Path(rel).as_posix()

    manifest = {"dependencies": deps, "testables": testables}
    (packages_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")

    # Unity refuses to open a folder as a project without Assets/.
    (project / "Assets").mkdir(parents=True, exist_ok=True)

    settings = project / "ProjectSettings"
    settings.mkdir(parents=True, exist_ok=True)
    (settings / "ProjectVersion.txt").write_text(f"m_EditorVersion: {args.unity_version}\n", encoding="utf-8")

    try:
        shown = project.relative_to(root).as_posix()
    except ValueError:
        shown = project.as_posix()
    print(f"Generated {shown} with: {', '.join(names) or 'no packages'} (testable: {', '.join(testables) or 'none'})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
