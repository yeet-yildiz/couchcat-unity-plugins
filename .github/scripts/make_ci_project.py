"""Generate a throwaway Unity project that references every package in Packages/.

Usage: python3 .github/scripts/make_ci_project.py <project_dir> <unity_version>

Every plugin is added with a file: path and marked testable, so its Tests/ run.
The same layout works for a local Sandbox/ project.
"""
import json
import os
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TEST_FRAMEWORK = ("com.unity.test-framework", "1.5.1")


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    project = (ROOT / sys.argv[1]).resolve()
    unity_version = sys.argv[2]

    names = sorted(p.parent.name for p in (ROOT / "Packages").glob("*/package.json"))
    packages_dir = project / "Packages"
    packages_dir.mkdir(parents=True, exist_ok=True)

    deps = {TEST_FRAMEWORK[0]: TEST_FRAMEWORK[1]}
    for name in names:
        rel = os.path.relpath(ROOT / "Packages" / name, packages_dir)
        deps[name] = "file:" + Path(rel).as_posix()

    manifest = {"dependencies": deps, "testables": names}
    (packages_dir / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")

    # Unity refuses to open a folder as a project without Assets/.
    (project / "Assets").mkdir(parents=True, exist_ok=True)

    settings = project / "ProjectSettings"
    settings.mkdir(parents=True, exist_ok=True)
    (settings / "ProjectVersion.txt").write_text(f"m_EditorVersion: {unity_version}\n", encoding="utf-8")

    print(f"Generated {project.relative_to(ROOT).as_posix()} with: {', '.join(names) or 'no packages'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
