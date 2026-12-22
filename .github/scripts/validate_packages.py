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

import doc_links
from cs_source import DETERMINISM, FIND, IVT, UNGUARDED_INVOKE, Scopes, blank_directives, line_of, scan, strip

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
    if not isinstance(config, dict):
        return {"levels": {c: "fail" for c in CONFIGURABLE_CHECKS}}, ["the top level must be a JSON object"]
    levels = config.get("levels")
    if not isinstance(levels, dict):
        problems.append("'levels' must be an object")
        levels = {}
    config["levels"] = levels
    for section in ("docLinks", "prSize"):
        if section in config and not isinstance(config[section], dict):
            problems.append(f"'{section}' must be an object")
            config[section] = {}
    for check, level in levels.items():
        if check not in CONFIGURABLE_CHECKS:
            problems.append(f"unknown check id '{check}'")
        elif level not in LEVELS:
            problems.append(f"level of '{check}' must be 'warn' or 'fail', not {level!r}")
    for check in CONFIGURABLE_CHECKS:
        if check not in levels:
            problems.append(f"missing check id '{check}'")
    guids = config.get("allowedGuids", {})
    if not isinstance(guids, dict) or not all(isinstance(k, str) and isinstance(v, str) for k, v in guids.items()):
        problems.append("'allowedGuids' must be an object of asmdef GUID -> assembly name")
        config["allowedGuids"] = {}
    sources = config.get("timeSourcePackages", [])
    if not isinstance(sources, list) or not all(isinstance(s, str) for s in sources):
        problems.append("'timeSourcePackages' must be a list of package names")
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


GUID_LINE = re.compile(r"^guid:\s*([0-9a-fA-F]+)", re.M)


def check_duplicate_guids(ctx: Context, packages: list[Path]) -> None:
    """Every .meta needs its own GUID across all packages: a copied .meta silently merges two assets."""
    seen: dict[str, Path] = {}
    for pkg in packages:
        for meta in sorted(pkg.rglob("*.meta")):
            if unity_ignores(meta, pkg):
                continue
            m = GUID_LINE.search(meta.read_text(encoding="utf-8-sig"))
            if not m:
                continue
            guid = m.group(1).lower()
            if guid in seen:
                ctx.add("meta", meta, f"has the same guid as {seen[guid].relative_to(ctx.root).as_posix()}; "
                                       "give it a unique one (delete the .meta and let Unity or new_package.py make it)")
            else:
                seen[guid] = meta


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
        if unity_ignores(asmdef_path, pkg):
            continue
        ctx.load_json(asmdef_path)  # reports invalid JSON


# ---------------------------------------------------------------------------
# Package and assembly index
# ---------------------------------------------------------------------------

@dataclass
class Package:
    name: str
    dir: Path
    manifest: dict
    tier: object  # 0..3, "provider", or None when missing/invalid
    deterministic: bool
    ivt_allow: list
    version: str | None
    deps: list  # in-repo com.couchcat.* dependencies


@dataclass
class Asmdef:
    name: str
    package: str
    path: Path
    rel: str  # path inside the package, with forward slashes
    data: dict

    @property
    def is_test(self) -> bool:
        return self.rel.startswith("Tests/")


class Index:
    def __init__(self, ctx: Context, package_dirs: list[Path]):
        self.packages: dict[str, Package] = {}
        self.asmdefs: dict[str, Asmdef] = {}
        self.by_guid: dict[str, Asmdef] = {}
        local = {d.name for d in package_dirs}
        for pkg in package_dirs:
            manifest_path = pkg / "package.json"
            if not manifest_path.is_file():
                continue
            try:
                manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
            except (OSError, json.JSONDecodeError):
                continue  # already reported by check_package
            couch = manifest.get("couchcat") if isinstance(manifest.get("couchcat"), dict) else {}
            tier = couch.get("tier")
            if not (tier == "provider" or (isinstance(tier, int) and not isinstance(tier, bool) and 0 <= tier <= 3)):
                tier = None
            deps = [d for d in manifest.get("dependencies", {}) if d in local]
            self.packages[pkg.name] = Package(pkg.name, pkg, manifest, tier, bool(couch.get("deterministic")),
                                              list(couch.get("internalsVisibleTo", [])), manifest.get("version"), deps)
            for path in sorted(pkg.rglob("*.asmdef")):
                if unity_ignores(path, pkg):
                    continue  # Samples~, Documentation~ and hidden folders are never compiled
                try:
                    data = json.loads(path.read_text(encoding="utf-8-sig"))
                except (OSError, json.JSONDecodeError):
                    continue
                asm = Asmdef(data.get("name", path.stem), pkg.name, path, path.relative_to(pkg).as_posix(), data)
                self.asmdefs[asm.name] = asm
                meta = path.with_name(path.name + ".meta")
                if meta.is_file():
                    m = re.search(r"^guid:\s*([0-9a-fA-F]+)", meta.read_text(encoding="utf-8"), re.M)
                    if m:
                        self.by_guid[m.group(1).lower()] = asm

    def resolve(self, ref: str) -> Asmdef | None:
        if ref.startswith("GUID:"):
            return self.by_guid.get(ref[5:].lower())
        return self.asmdefs.get(ref)

    def assembly_of(self, cs: Path, pkg_dir: Path) -> Asmdef | None:
        """The assembly a C# file is compiled into, or None if it is not one of this repo's."""
        path = assembly_file(cs, pkg_dir)
        if path is not None and path.suffix == ".asmref":
            try:
                return self.resolve(str(json.loads(path.read_text(encoding="utf-8-sig")).get("reference")))
            except (OSError, ValueError, AttributeError):
                return None
        return next((asm for asm in self.asmdefs.values() if asm.path == path), None)

    def refs(self, asm: Asmdef):
        """Yields (reference text, resolved asmdef or None) for an asmdef's references."""
        for ref in asm.data.get("references", []):
            yield ref, self.resolve(ref)


def assembly_file(cs: Path, pkg_dir: Path) -> Path | None:
    """The .asmdef or .asmref that decides which assembly a C# file is compiled into: the nearest one above it."""
    folder = cs.parent
    while True:
        for pattern in ("*.asmdef", "*.asmref"):
            found = sorted(folder.glob(pattern))
            if found:
                return found[0]
        if folder == pkg_dir:
            return None
        folder = folder.parent


def is_provider(pkg: Package) -> bool:
    return pkg.tier == "provider"


def find_cycles(graph: dict[str, list[str]]) -> list[list[str]]:
    """Depth-first search with white/grey/black colouring. Returns each back-edge cycle once."""
    color: dict[str, int] = {}
    cycles = []

    def visit(node: str, stack: list[str]) -> None:
        color[node] = 1
        stack.append(node)
        for nxt in graph.get(node, []):
            if color.get(nxt, 0) == 0:
                visit(nxt, stack)
            elif color[nxt] == 1:
                cycles.append(stack[stack.index(nxt):] + [nxt])
        stack.pop()
        color[node] = 2

    for node in sorted(graph):
        if color.get(node, 0) == 0:
            visit(node, [])
    return cycles


# ---------------------------------------------------------------------------
# R1-R4: the package graph
# ---------------------------------------------------------------------------

def check_r1(ctx: Context, index: Index) -> None:
    packages = {n: sorted(p.deps) for n, p in index.packages.items()}
    for cycle in find_cycles(packages):
        ctx.add("R1-cycles", index.packages[cycle[0]].dir / "package.json",
                "packages depend on each other in a cycle: " + " -> ".join(cycle))
    assemblies = {}
    for asm in index.asmdefs.values():
        assemblies[asm.name] = sorted({r.name for _, r in index.refs(asm) if r is not None})
    for cycle in find_cycles(assemblies):
        ctx.add("R1-cycles", index.asmdefs[cycle[0]].path,
                "assemblies reference each other in a cycle: " + " -> ".join(cycle))


def check_r2(ctx: Context, index: Index) -> None:
    for pkg in index.packages.values():
        manifest_path = pkg.dir / "package.json"
        if pkg.tier is None:
            ctx.add("R2-tiers", manifest_path,
                    'missing or invalid "couchcat": {"tier": ...} (0 to 3, or "provider")')
            continue
        for dep_name in pkg.deps:
            dep = index.packages.get(dep_name)
            if dep is None:
                continue  # no readable package.json; reported separately
            if is_provider(dep):
                ctx.add("R2-tiers", manifest_path, f"depends on provider package '{dep_name}'; nothing may depend on a provider")
            elif is_provider(pkg):
                continue  # a provider may depend on any non-provider
            elif dep.tier is None:
                continue  # reported on the dependency itself
            elif dep.tier >= pkg.tier:
                ctx.add("R2-tiers", manifest_path,
                        f"tier {pkg.tier} package depends on '{dep_name}' of tier {dep.tier}; "
                        "dependencies must be of a strictly lower tier")


def check_r3(ctx: Context, index: Index) -> None:
    for pkg in index.packages.values():
        declared = set(pkg.deps)
        used: dict[str, Asmdef] = {}
        for asm in (a for a in index.asmdefs.values() if a.package == pkg.name):
            for ref, target in index.refs(asm):
                if target is None:
                    if ref.startswith("CouchCat."):
                        ctx.add("R3-asmdef-deps", asm.path, f"references '{ref}', which is not an assembly in this repo")
                    continue
                if target.package == pkg.name:
                    continue
                if asm.is_test:
                    if target.package not in declared:
                        ctx.add("R3-asmdef-deps", asm.path,
                                f"test assembly references '{ref}' of '{target.package}', which '{pkg.name}' does not declare")
                else:
                    used.setdefault(target.package, asm)
        for dep, asm in sorted(used.items()):
            if dep not in declared:
                ctx.add("R3-asmdef-deps", asm.path, f"references '{dep}', which is not in package.json dependencies")
        for dep in sorted(declared - set(used)):
            ctx.add("R3-asmdef-deps", pkg.dir / "package.json",
                    f"declares '{dep}' but no runtime or editor assembly references it")
        for cs in sorted(pkg.dir.rglob("*.cs")):
            if unity_ignores(cs, pkg.dir):
                continue
            if assembly_file(cs, pkg.dir) is None:
                ctx.add("R3-asmdef-deps", cs, "C# file is not under any .asmdef or .asmref in this package")


# Third-party namespaces R4 keeps out of every package but the provider that owns them.
THIRD_PARTY = ("Mirror", "Steamworks")

# These cover `using X;`, `global using X;`, `using static X.Y;`, `using A = X.Y;` and a fully qualified `X.Y`.
THIRD_PARTY_USING = re.compile(
    r"(?:^|[;{}])\s*(?:global\s+)?using\s+(?:static\s+)?(?:@?\w+\s*=\s*)?(?:global\s*::\s*)?@?(?P<name>Mirror|Steamworks)\b"
    r"(?!\s*=)",  # `using Mirror = X;` only names an alias
    re.M)
THIRD_PARTY_QUALIFIED = re.compile(
    r"(?<!\w)(?P<global>global\s*::\s*)?@?(?P<name>Mirror|Steamworks)\s*\.\s*@?\w")

# From the start of a statement: `using A = ` or `using static `.
USING_TARGET = re.compile(r"\s*(?:global\s+)?using\s+(?:static\b|@?\w+\s*=)")


def check_r4(ctx: Context, index: Index) -> None:
    allowed_guids = {TESTRUNNER_GUID} | {g.lower() for g in ctx.config.get("allowedGuids", {})}
    for asm in index.asmdefs.values():
        for ref in asm.data.get("references", []) + asm.data.get("precompiledReferences", []):
            if not isinstance(ref, str):
                continue
            if (re.match(r"^Mirror($|\.)", ref) or re.match(r"^Mirror.*\.dll$", ref)) and asm.package != MIRROR_PACKAGE:
                ctx.add("R4-third-party", asm.path, f"references '{ref}'; only {MIRROR_PACKAGE} may depend on Mirror")
            if re.search(r"(?i)facepunch", ref) and not asm.package.endswith(".steam"):
                ctx.add("R4-third-party", asm.path, f"references '{ref}'; only *.steam packages may depend on Facepunch")
            # Unity's inspector writes references as GUIDs, so a name check alone misses Mirror or Facepunch
            # added that way. A GUID that is neither one of this repo's assemblies nor allow-listed is refused.
            if (ref.startswith("GUID:") and asm.package != MIRROR_PACKAGE and not asm.package.endswith(".steam")
                    and index.resolve(ref) is None and ref[5:].lower() not in allowed_guids):
                ctx.add("R4-third-party", asm.path,
                        f"references assembly '{ref}', which is not in this repo, so it could be Mirror or Facepunch. "
                        "Reference it by name, or add its GUID to \"allowedGuids\" in .github/couchcat-checks.json "
                        "(see AGENTS.md).")
    files = []
    for pkg in index.packages.values():
        for cs in sorted(pkg.dir.rglob("*.cs")):
            if not unity_ignores(cs, pkg.dir):
                text = strip(cs.read_text(encoding="utf-8-sig"))
                files.append(SourceFile(cs, pkg, index.assembly_of(cs, pkg.dir), blank_directives(text), Scopes(text)))
    own = OwnNames(index, files)
    for file in files:
        hits = [(m["name"], m.start("name"), "") for m in THIRD_PARTY_USING.finditer(file.text)]
        # `namespace Steamworks {}` adds to the real namespace: code in it sees Facepunch without naming it.
        hits += [(d.name, d.offset, "") for d in file.scopes.declarations
                 if d.name in THIRD_PARTY and not d.is_type and d.may_be_global]
        hits += [(m["name"], m.start("name"), own.hint(m["name"], file)) for m in THIRD_PARTY_QUALIFIED.finditer(file.text)
                 if not is_member(file.text, m.start()) and not own.binds(m["name"], m.start("name"), bool(m["global"]), file)]
        reported = set()
        for name, offset, hint in hits:
            allowed = file.package.name == MIRROR_PACKAGE if name == "Mirror" else file.package.name.endswith(".steam")
            line = line_of(file.text, offset)
            if not allowed and line not in reported:
                reported.add(line)
                ctx.add("R4-third-party", file.path, f"uses {name} outside the package allowed to use it{hint}", line)


def is_member(text: str, offset: int) -> bool:
    """True for the `Mirror` of `Ui.Mirror`, also when a line break follows the dot, but not of the range `..Mirror.X`."""
    before = text[:offset].rstrip()
    return before.endswith(".") and not before.endswith("..")


@dataclass
class SourceFile:
    path: Path
    package: Package
    assembly: Asmdef | None
    text: str  # without comments, strings and preprocessor lines
    scopes: Scopes


class OwnNames:
    """Tells our own types and namespaces named Mirror or Steamworks from the real ones.

    `Mirror.X` is ours only where C# is sure to find our declaration before the real, global namespace.
    When in doubt it is reported, and `hint` says how to make it certain."""

    def __init__(self, index: Index, files: list[SourceFile]):
        self.index = index
        # Keys: (assembly, name, path it is declared in). An assembly sees all of its own declarations, but only
        # the public types of the ones it references.
        self.types, self.public_types, self.namespaces = set(), set(), set()
        for file in files:
            for d in file.scopes.declarations:
                if d.name not in THIRD_PARTY or not d.is_certain:
                    continue
                key = (self._assembly(file), d.name, d.path)
                if d.is_type:
                    self.types.add(key)
                    if d.is_public and not d.in_type:
                        self.public_types.add(key)
                elif d.path:  # a top-level `namespace Mirror` is the real one, with our code added
                    self.namespaces.add(key)
        self.packages = {(file.package.name, d.name) for file in files for d in file.scopes.declarations
                         if d.is_type or d.path}

    @staticmethod
    def _assembly(file: SourceFile) -> str:
        if file.assembly:
            return file.assembly.name
        # An .asmref to an assembly outside this repo, or no assembly at all. Only the files next to it surely share it.
        return str(assembly_file(file.path, file.package.dir) or file.package.dir)

    def _is_type(self, name: str, path: tuple[str, ...], file: SourceFile) -> bool:
        if (self._assembly(file), name, path) in self.types:
            return True
        return file.assembly is not None and any(
            target is not None and (target.name, name, path) in self.public_types
            for _, target in self.index.refs(file.assembly))

    def binds(self, name: str, offset: int, is_global: bool, file: SourceFile) -> bool:
        """True if `name.X` at this offset, or `global::name.X`, can only be a declaration of ours."""
        if is_global:
            return self._is_type(name, (), file)
        path, usings, aliases = file.scopes.at(offset)
        statement = max(file.text.rfind(c, 0, offset) for c in ";{}") + 1
        if USING_TARGET.match(file.text, statement):  # C# looks up the target without the usings next to it
            usings, aliases = (), ()
        elif name == "Mirror":
            # A real global namespace wins over a `using` at the top of the file. Facepunch's DLL is visible to
            # every assembly, but Mirror only to one that references it, and that is reported above.
            usings = usings + file.scopes.file_usings
        if name in aliases:  # what the alias stands for is checked where it is defined
            return True
        return (any(self._is_type(name, path[:i], file) or (self._assembly(file), name, path[:i]) in self.namespaces
                    for i in range(len(path) + 1))
                or any(self._is_type(name, using, file) for using in usings))

    def hint(self, name: str, file: SourceFile) -> str:
        if (file.package.name, name) not in self.packages:
            return ""
        return (f". If you mean your own {name}, write more of its name: Ui.{name}.X for a type in a namespace Ui, "
                f"this.{name}.X for a member (see G4 in AGENTS.md)")


# ---------------------------------------------------------------------------
# InternalsVisibleTo
# ---------------------------------------------------------------------------

def check_internals_visible_to(ctx: Context, index: Index) -> None:
    """InternalsVisibleTo may only name the package's own Tests/ and Editor/ assemblies, or an allow-listed one."""
    for pkg in index.packages.values():
        own = {a.name for a in index.asmdefs.values()
               if a.package == pkg.name and (a.rel.startswith("Tests/") or a.rel.startswith("Editor/"))}
        for cs in sorted(pkg.dir.rglob("*.cs")):
            if unity_ignores(cs, pkg.dir):
                continue
            text = strip(cs.read_text(encoding="utf-8-sig"), keep_strings=True)
            for m in IVT.finditer(text):
                name = m.group(1).split(",")[0].strip()
                if name in own or name in pkg.ivt_allow:
                    continue
                ctx.add("internals-visible-to", cs,
                        f"InternalsVisibleTo(\"{name}\") is not one of this package's Tests/ or Editor/ assemblies. "
                        'Prefer public API, or add it to "couchcat": {"internalsVisibleTo": [...]} in package.json '
                        "with the reason in the PR.", line_of(text, m.start()))


# ---------------------------------------------------------------------------
# Code patterns (package-root Runtime/ only; see cs_source.py for what they can't see)
# ---------------------------------------------------------------------------

def check_code_patterns(ctx: Context, index: Index) -> None:
    time_sources = set(ctx.config.get("timeSourcePackages", []))
    for pkg in index.packages.values():
        runtime = pkg.dir / "Runtime"
        if not runtime.is_dir():
            continue
        determinism_marker = "time-source" if pkg.name in time_sources else None
        scan_determinism = pkg.deterministic or pkg.name in time_sources
        for cs in sorted(runtime.rglob("*.cs")):
            if unity_ignores(cs, pkg.dir):
                continue
            text = cs.read_text(encoding="utf-8-sig")
            if pkg.name == "com.couchcat.net":
                advice = "Raise the event through SafeEvents, or explain with `// unguarded: <reason>`."
            else:  # SafeEvents is internal to net; SafeEvent<T> for everyone is planned in #11
                advice = ("Guard each handler call yourself, or explain with `// unguarded: <reason>` "
                          "(a shared SafeEvent<T> is planned in #11).")
            for line, _ in scan(text, UNGUARDED_INVOKE, "unguarded"):
                ctx.add("unguarded-invoke", cs,
                        "`?.Invoke(` lets one throwing subscriber stop the others. " + advice, line)
            for line, hit in scan(text, FIND, "find"):
                ctx.add("find", cs, f"`{hit}` looks things up by search. Pass the dependency in, "
                        "or explain with `// find: <reason>`.", line)
            if scan_determinism:
                for kind, pattern in DETERMINISM:
                    for line, hit in scan(text, pattern, determinism_marker):
                        how = ("Authority logic must be reproducible: use NetRandom, IGameClock and timers, not "
                               "engine or system clocks, random or coroutines.")
                        if determinism_marker:
                            how = f"Use IGameClock instead, or mark a real time source with `// {determinism_marker}: <reason>`."
                        ctx.add("determinism", cs, f"`{hit}` ({kind}). {how}", line)


# ---------------------------------------------------------------------------
# PlayMode presence
# ---------------------------------------------------------------------------

TESTRUNNER_GUID = "27619889b8ba8c24980f49ee34dbb44a"  # UnityEngine.TestRunner, as the inspector writes it
TEST_ATTRIBUTE = re.compile(r"\[\s*(?:[\w.]+\.)?(?:UnityTest|Test|TestCase|TestCaseSource|Theory)\b")


def has_playmode_tests(index: Index, pkg: Package) -> bool:
    """A test assembly that runs in play mode (all platforms) and holds at least one [Test] or [UnityTest]."""
    for asm in index.asmdefs.values():
        if asm.package != pkg.name or not asm.is_test:
            continue
        data = asm.data
        if data.get("includePlatforms"):
            continue
        refs = [r for r in data.get("references", []) if isinstance(r, str)]
        if "UnityEngine.TestRunner" not in refs and f"guid:{TESTRUNNER_GUID}" not in (r.lower() for r in refs):
            continue
        if "UNITY_INCLUDE_TESTS" not in data.get("defineConstraints", []):
            continue
        for cs in asm.path.parent.rglob("*.cs"):
            nested = [a for a in asm.path.parent.rglob("*.asmdef") if a != asm.path and a.parent in cs.parents]
            if nested:
                continue  # belongs to a nested assembly
            if TEST_ATTRIBUTE.search(strip(cs.read_text(encoding="utf-8-sig"))):
                return True
    return False


def check_playmode_tests(ctx: Context, index: Index) -> None:
    for pkg in index.packages.values():
        runtime = pkg.dir / "Runtime"
        if not runtime.is_dir() or not any(not unity_ignores(p, pkg.dir) for p in runtime.rglob("*.cs")):
            continue
        if not has_playmode_tests(index, pkg):
            ctx.add("playmode-tests", pkg.dir / "package.json",
                    "has Runtime code but no PlayMode test assembly with a test. Create one with "
                    f"`python scripts/new_package.py add-playmode {pkg.name}`, then write real tests.")


def check_doc_links(ctx: Context) -> None:
    exclude = ctx.config.get("docLinks", {}).get("exclude", [])
    for md, line, msg in doc_links.check(ctx.root, exclude):
        ctx.add("doc-links", md, msg, line)


# ---------------------------------------------------------------------------
# Release rules
# ---------------------------------------------------------------------------

TAG_RE = re.compile(r"^v(\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)$")


def changelog_headings(pkg: Package) -> set[str] | None:
    path = pkg.dir / "CHANGELOG.md"
    if not path.is_file():
        return None
    return {m.group(1) for m in re.finditer(r"^##\s*\[([^\]]+)\]", path.read_text(encoding="utf-8-sig"), re.M)}


def check_release_rules(ctx: Context, index: Index) -> None:
    packages = list(index.packages.values())
    if not packages:
        return
    # Lockstep: one repo-wide version, so a tag means the same thing for every package.
    versions = [p.version for p in packages if p.version]
    if versions:
        common = max(sorted(set(versions)), key=versions.count)
        for pkg in packages:
            manifest_path = pkg.dir / "package.json"
            if pkg.version and pkg.version != common:
                ctx.add("lockstep", manifest_path, f"version {pkg.version} differs from the other packages ({common})")
            for dep in pkg.deps:
                wanted = pkg.manifest["dependencies"][dep]
                if wanted != common:
                    ctx.add("lockstep", manifest_path, f"depends on {dep} {wanted}, but the repo version is {common}")
    for pkg in packages:
        headings = changelog_headings(pkg)
        if headings is None:
            ctx.add("changelog", pkg.dir, "missing CHANGELOG.md")
        elif "Unreleased" not in headings and pkg.version not in headings:
            ctx.add("changelog", pkg.dir / "CHANGELOG.md",
                    f"needs a `## [Unreleased]` or `## [{pkg.version}]` heading")
        if ctx.unity_mm and pkg.manifest.get("unity") != ctx.unity_mm:
            ctx.add("unity-version", pkg.dir / "package.json",
                    f'"unity" is {pkg.manifest.get("unity")!r}, but CI tests Unity {ctx.unity_mm}')

    if ctx.release_tag is not None:
        m = TAG_RE.match(ctx.release_tag)
        if not m:
            ctx.add("release-tag", "package.json",
                    f"tag '{ctx.release_tag}' must look like v1.2.3: one tag for the whole repo, not per package")
            return
        version = m.group(1)
        for pkg in packages:
            if pkg.version != version:
                ctx.add("release-tag", pkg.dir / "package.json", f"version {pkg.version} does not match tag {ctx.release_tag}")
            headings = changelog_headings(pkg)
            if headings is not None and version not in headings:
                ctx.add("release-tag", pkg.dir / "CHANGELOG.md", f"has no `## [{version}]` heading for this release")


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
    check_duplicate_guids(ctx, packages)
    index = Index(ctx, packages)
    check_r1(ctx, index)
    check_r2(ctx, index)
    check_r3(ctx, index)
    check_r4(ctx, index)
    check_internals_visible_to(ctx, index)
    check_code_patterns(ctx, index)
    check_playmode_tests(ctx, index)
    check_doc_links(ctx)
    check_release_rules(ctx, index)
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
