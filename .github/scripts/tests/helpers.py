"""Shared helpers for the check tests. Standard library only (CI has no pytest)."""
import json
import shutil
import sys
import tempfile
import unittest
import uuid
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parents[1]
GOOD = Path(__file__).resolve().parent / "fixtures" / "good"
if str(SCRIPTS) not in sys.path:
    sys.path.insert(0, str(SCRIPTS))

import validate_packages as vp  # noqa: E402


def all_fail_config(**extra):
    config = {"levels": {check: "fail" for check in vp.CONFIGURABLE_CHECKS},
              "timeSourcePackages": [], "prSize": {"limit": 600}, "docLinks": {"exclude": []}}
    config.update(extra)
    return config


def write(root, rel, text):
    """Writes a file, and a .meta for it and for any new folder, so a mutation never trips the meta check."""
    path = Path(root) / rel
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8", newline="\n")
    if not path.name.endswith(".meta"):
        _meta(path)
    parent = path.parent
    while parent != Path(root) and parent.parent.name != "" and parent.name != "Packages":
        if parent.parent.name == "Packages":
            break
        _meta(parent, folder=True)
        parent = parent.parent
    return path


def _meta(path, folder=False):
    meta = path.with_name(path.name + ".meta")
    if not meta.exists():
        meta.write_text(f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n"
                        + ("folderAsset: yes\n" if folder else ""), encoding="utf-8", newline="\n")


def edit_json(root, rel, fn):
    path = Path(root) / rel
    data = json.loads(path.read_text(encoding="utf-8"))
    fn(data)  # fn mutates the data in place; its return value is ignored
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8", newline="\n")


def run(root, config=None, **kwargs):
    return vp.run(root, config or all_fail_config(), **kwargs)


def ids(findings):
    return {f.check for f in findings}


class RepoTest(unittest.TestCase):
    """Each test gets its own copy of the good fixture in self.root."""

    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name) / "repo"
        shutil.copytree(GOOD, self.root)

    def findings(self, config=None, **kwargs):
        return run(self.root, config, unity_mm=kwargs.pop("unity_mm", "6000.3"), **kwargs)

    def assertOnly(self, check, findings):
        self.assertEqual({check}, ids(findings), [vp.format_finding(f) for f in findings])

    def assertClean(self, findings):
        self.assertEqual([], [vp.format_finding(f) for f in findings])
