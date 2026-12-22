"""Create a new package that already follows the repo's rules, or add a PlayMode test assembly to one.

    python scripts/new_package.py new <name> --tier {0,1,2,3,provider} [--depends net,core]
                                  [--deterministic] [--assembly CouchCat.Name] [--display "CouchCat Name"]
    python scripts/new_package.py add-playmode <package>

`new` writes the package.json (with its tier), README, CHANGELOG, a runtime assembly, an EditMode
test assembly and a PlayMode test assembly with one placeholder test each, plus every .meta file
(git-installed packages are read-only, so Unity can't create them). It then runs the validator on
the result and exits 1 if anything fails.

Replace the placeholder tests with real ones (AGENTS.md rule T1).
"""
from __future__ import annotations

import argparse
import json
import re
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / ".github" / "scripts"))

NAME_RE = re.compile(r"^[a-z][a-z0-9]*(\.[a-z][a-z0-9]*)*$")
PREFIX = "com.couchcat."

IMPORTERS = {
    "folder": "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
    "text": "TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
    "manifest": "PackageManifestImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
    "asmdef": "AssemblyDefinitionImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
    "cs": "",
}


class Writer:
    """Writes files and their .meta files, creating folder metas for every new folder below the package."""

    def __init__(self, package_dir: Path):
        self.package_dir = package_dir
        self.written: list[Path] = []

    def _meta(self, path: Path, kind: str) -> None:
        meta = path.with_name(path.name + ".meta")
        if meta.exists():
            return
        meta.write_text(f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n{IMPORTERS[kind]}", encoding="utf-8", newline="\n")

    def folder(self, path: Path) -> None:
        if path == self.package_dir.parent or path == self.package_dir:
            path.mkdir(parents=True, exist_ok=True)
            return
        self.folder(path.parent)
        path.mkdir(exist_ok=True)
        self._meta(path, "folder")

    def file(self, rel: str, text: str) -> Path:
        path = self.package_dir / rel
        self.folder(path.parent)
        path.write_text(text, encoding="utf-8", newline="\n")
        kind = {".json": "manifest" if path.name == "package.json" else "text", ".md": "text",
                ".asmdef": "asmdef", ".cs": "cs"}.get(path.suffix, "text")
        self._meta(path, kind)
        self.written.append(path)
        return path


def pascal(segment: str) -> str:
    return segment[:1].upper() + segment[1:]


def default_assembly(name: str) -> str:
    return "CouchCat." + ".".join(pascal(s) for s in name.split("."))


def asmdef(name: str, references: list[str], editor: bool = False, test: bool = False, namespace: str | None = None) -> str:
    data = {
        "name": name,
        "rootNamespace": namespace or name,
        "references": references,
        "includePlatforms": ["Editor"] if editor else [],
        "excludePlatforms": [],
        "allowUnsafeCode": False,
        "overrideReferences": test,
        "precompiledReferences": ["nunit.framework.dll"] if test else [],
        "autoReferenced": not test,
        "defineConstraints": ["UNITY_INCLUDE_TESTS"] if test else [],
        "versionDefines": [],
        "noEngineReferences": False,
    }
    return json.dumps(data, indent=4) + "\n"


def edit_test(asm: str, cls: str) -> str:
    return (
        "using System.Reflection;\n"
        "using NUnit.Framework;\n\n"
        f"namespace {asm}.Tests\n{{\n"
        f"    public class {cls}AssemblyTests\n    {{\n"
        "        [Test]\n"
        "        public void RuntimeAssembly_Loads()\n        {\n"
        f"            Assert.DoesNotThrow(() => Assembly.Load(\"{asm}\"));\n"
        "        }\n    }\n}\n"
    )


def playmode_test(asm: str, cls: str) -> str:
    return (
        "using System.Collections;\n"
        "using System.Reflection;\n"
        "using NUnit.Framework;\n"
        "using UnityEngine.TestTools;\n\n"
        f"namespace {asm}.Tests\n{{\n"
        "    // Placeholder: replace with real PlayMode tests (AGENTS.md rule T1).\n"
        f"    public class {cls}PlayModeSmokeTests\n    {{\n"
        "        [UnityTest]\n"
        "        public IEnumerator RuntimeAssembly_LoadsInPlayMode()\n        {\n"
        "            yield return null;\n"
        f"            Assert.DoesNotThrow(() => Assembly.Load(\"{asm}\"));\n"
        "        }\n    }\n}\n"
    )


def add_playmode_files(writer: Writer, asm: str, cls: str, references: list[str]) -> None:
    writer.file(f"Tests/PlayMode/{asm}.PlayModeTests.asmdef",
                asmdef(f"{asm}.PlayModeTests", [asm] + references + ["UnityEngine.TestRunner"],
                       test=True, namespace=f"{asm}.Tests"))
    writer.file(f"Tests/PlayMode/{cls}PlayModeSmokeTests.cs", playmode_test(asm, cls))


def package_dirs(root: Path) -> dict[str, Path]:
    return {p.parent.name: p.parent for p in sorted((root / "Packages").glob("*/package.json"))}


def package_tier(pkg_dir: Path):
    try:
        couch = json.loads((pkg_dir / "package.json").read_text(encoding="utf-8-sig")).get("couchcat")
    except (OSError, json.JSONDecodeError):
        return None
    return couch.get("tier") if isinstance(couch, dict) else None


def lockstep_version(root: Path) -> str:
    versions = set()
    for pkg in package_dirs(root).values():
        versions.add(json.loads((pkg / "package.json").read_text(encoding="utf-8-sig")).get("version"))
    versions.discard(None)
    return versions.pop() if len(versions) == 1 else "0.1.0"


def unity_major_minor(root: Path) -> str:
    ci = root / ".github" / "workflows" / "ci.yml"
    if ci.is_file():
        m = re.search(r"^\s*UNITY_VERSION:\s*(\d+\.\d+)\.", ci.read_text(encoding="utf-8"), re.M)
        if m:
            return m.group(1)
    return "6000.3"


def runtime_asmdef_name(pkg_dir: Path) -> str:
    found = sorted((pkg_dir / "Runtime").glob("*.asmdef"))
    if len(found) != 1:
        raise SystemExit(f"error: expected exactly one asmdef in {pkg_dir.name}/Runtime, found {len(found)}")
    return json.loads(found[0].read_text(encoding="utf-8-sig"))["name"]


def validate(root: Path) -> int:
    import validate_packages as vp
    config, problems = vp.load_config(root / ".github" / "couchcat-checks.json")
    findings = vp.run(root, config, vp.unity_major_minor(root))
    failing = [f for f in findings if f.level == "fail"]
    for f in findings:
        print(vp.format_finding(f))
    return 1 if failing or problems else 0


def cmd_new(args) -> int:
    root = Path(args.root).resolve()
    short = args.name[len(PREFIX):] if args.name.startswith(PREFIX) else args.name
    if not NAME_RE.match(short):
        print(f"error: '{short}' is not a valid package name (lowercase letters and digits, dot separated)")
        return 2
    name = PREFIX + short
    existing = package_dirs(root)
    if name in existing or (root / "Packages" / name).exists():
        print(f"error: {name} already exists")
        return 2
    deps = []
    for dep in [d for d in args.depends.split(",") if d]:
        dep_name = dep if dep.startswith(PREFIX) else PREFIX + dep
        if dep_name not in existing:
            print(f"error: dependency {dep_name} is not in this repo")
            return 2
        deps.append(dep_name)
    tier = args.tier if args.tier == "provider" else int(args.tier)
    # R2, before anything is written, so a corrected retry doesn't hit "already exists".
    for dep_name in deps:
        dep_tier = package_tier(existing[dep_name])
        if dep_tier == "provider":
            print(f"error: {dep_name} is a provider; nothing may depend on a provider")
            return 2
        if tier != "provider" and isinstance(dep_tier, int) and dep_tier >= tier:
            print(f"error: a tier {tier} package cannot depend on {dep_name} (tier {dep_tier}); "
                  f"dependencies must be of a strictly lower tier. Use --tier {dep_tier + 1} or higher.")
            return 2

    asm = args.assembly or default_assembly(short)
    cls = "".join(pascal(s) for s in short.split("."))
    version = lockstep_version(root)
    dep_asm = [runtime_asmdef_name(existing[d]) for d in deps]
    couch = {"tier": tier}
    if args.deterministic:
        couch["deterministic"] = True

    writer = Writer(root / "Packages" / name)
    writer.folder(root / "Packages" / name)
    manifest = {
        "name": name,
        "version": version,
        "displayName": args.display or "CouchCat " + " ".join(pascal(s) for s in short.split(".")),
        "description": "TODO: one sentence on what this package does.",
        "unity": unity_major_minor(root),
        "author": {"name": "CouchCat"},
        "dependencies": {d: version for d in deps},
        "couchcat": couch,
    }
    writer.file("package.json", json.dumps(manifest, indent=2) + "\n")
    install = "".join(f'"{d}": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/{d}#<tag>",\n'
                      for d in deps + [name])
    writer.file("README.md", f"# {manifest['displayName']}\n\nStatus: new.\n\n## Install\n\nAdd to your game's `Packages/manifest.json`, "
                f"with `<tag>` replaced by a release tag:\n\n```json\n{install.rstrip(chr(10)).rstrip(',')}\n```\n")
    writer.file("CHANGELOG.md", "# Changelog\n\n## [Unreleased]\n\n- Package created.\n")
    writer.file(f"Runtime/{asm}.asmdef", asmdef(asm, dep_asm))
    writer.file("Runtime/AssemblyInfo.cs",
                "using System.Runtime.CompilerServices;\n\n"
                f'[assembly: InternalsVisibleTo("{asm}.Tests")]\n[assembly: InternalsVisibleTo("{asm}.PlayModeTests")]\n')
    writer.file(f"Tests/Editor/{asm}.Tests.asmdef",
                asmdef(f"{asm}.Tests", [asm] + dep_asm + ["UnityEngine.TestRunner", "UnityEditor.TestRunner"], editor=True, test=True))
    writer.file(f"Tests/Editor/{cls}AssemblyTests.cs", edit_test(asm, cls))
    add_playmode_files(writer, asm, cls, dep_asm)

    print(f"Created Packages/{name} ({len(writer.written)} files plus .meta files).")
    status = validate(root)
    print("Next: fill in the package.json description, add the package to README.md and SYSTEMS.md, "
          "and run scripts/run-tests.ps1 (or .sh).")
    return status


def cmd_add_playmode(args) -> int:
    root = Path(args.root).resolve()
    short = args.package[len(PREFIX):] if args.package.startswith(PREFIX) else args.package
    name = PREFIX + short
    pkg_dir = package_dirs(root).get(name)
    if pkg_dir is None:
        print(f"error: {name} is not in this repo")
        return 2
    if list((pkg_dir / "Tests").glob("PlayMode/*.asmdef")) if (pkg_dir / "Tests").is_dir() else False:
        print(f"{name} already has a PlayMode test assembly.")
        return 0
    asm = runtime_asmdef_name(pkg_dir)
    cls = "".join(pascal(s) for s in short.split("."))
    manifest = json.loads((pkg_dir / "package.json").read_text(encoding="utf-8-sig"))
    refs = []
    for dep in manifest.get("dependencies", {}):
        if dep in package_dirs(root):
            refs.append(runtime_asmdef_name(package_dirs(root)[dep]))
    writer = Writer(pkg_dir)
    add_playmode_files(writer, asm, cls, refs)
    print(f"Added a PlayMode test assembly to {name}.")
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--root", default=str(ROOT), help=argparse.SUPPRESS)
    sub = parser.add_subparsers(dest="command", required=True)
    new = sub.add_parser("new", help="create a package")
    new.add_argument("name")
    new.add_argument("--tier", required=True, choices=["0", "1", "2", "3", "provider"])
    new.add_argument("--depends", default="")
    new.add_argument("--deterministic", action="store_true")
    new.add_argument("--assembly")
    new.add_argument("--display")
    new.set_defaults(func=cmd_new)
    add = sub.add_parser("add-playmode", help="add a PlayMode test assembly to an existing package")
    add.add_argument("package")
    add.set_defaults(func=cmd_add_playmode)
    args = parser.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
