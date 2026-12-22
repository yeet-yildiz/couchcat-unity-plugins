import contextlib
import io
import json
import sys
import unittest

from helpers import RepoTest, SCRIPTS, all_fail_config, run

REPO = SCRIPTS.parents[1]
sys.path.insert(0, str(REPO / "scripts"))
import new_package  # noqa: E402


def cli(root, *args):
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        code = new_package.main(["--root", str(root), *args])
    return code, out.getvalue()


class NewPackage(RepoTest):
    def test_a_generated_package_validates_clean_at_fail(self):
        code, out = cli(self.root, "new", "demo", "--tier", "1")
        self.assertEqual(0, code, out)
        self.assertClean(run(self.root, all_fail_config(), unity_mm="6000.3"))

    def test_a_generated_package_can_depend_on_the_first(self):
        self.assertEqual(0, cli(self.root, "new", "demo", "--tier", "1")[0])
        code, out = cli(self.root, "new", "demo2", "--tier", "2", "--depends", "demo")
        self.assertEqual(0, code, out)
        self.assertClean(run(self.root, all_fail_config(), unity_mm="6000.3"))
        manifest = json.loads((self.root / "Packages/com.couchcat.demo2/package.json").read_text())
        self.assertEqual({"com.couchcat.demo": "0.1.0"}, manifest["dependencies"])
        self.assertEqual({"tier": 2}, manifest["couchcat"])

    def test_the_default_assembly_name_matches_the_mirror_package_requirement(self):
        self.assertEqual("CouchCat.Net.Mirror", new_package.default_assembly("net.mirror"))

    def test_it_has_placeholder_tests_for_both_modes_and_unique_guids(self):
        cli(self.root, "new", "demo", "--tier", "0", "--deterministic")
        pkg = self.root / "Packages/com.couchcat.demo"
        self.assertTrue((pkg / "Tests/Editor/CouchCat.Demo.Tests.asmdef").is_file())
        self.assertTrue((pkg / "Tests/PlayMode/CouchCat.Demo.PlayModeTests.asmdef").is_file())
        self.assertIn("[UnityTest]", (pkg / "Tests/PlayMode/DemoPlayModeSmokeTests.cs").read_text())
        for asmdef in pkg.rglob("*.asmdef"):  # a script created in Unity must get the namespace of its neighbours
            namespace = json.loads(asmdef.read_text())["rootNamespace"]
            for cs in asmdef.parent.glob("*Tests.cs"):
                self.assertIn(f"namespace {namespace}\n", cs.read_text())
        guids = [line.split(":")[1].strip() for meta in self.root.rglob("*.meta")
                 for line in meta.read_text().splitlines() if line.startswith("guid:")]
        self.assertEqual(len(guids), len(set(guids)))
        self.assertTrue(json.loads((pkg / "package.json").read_text())["couchcat"]["deterministic"])

    def test_a_bad_tier_is_refused_before_anything_is_written_so_the_retry_works(self):
        for tier in ("1", "2"):  # alpha is tier 1, beta is tier 2
            with self.subTest(tier=tier):
                dep = "alpha" if tier == "1" else "beta"
                code, out = cli(self.root, "new", "demo", "--tier", tier, "--depends", dep)
                self.assertEqual(2, code)
                self.assertIn("strictly lower tier", out)
                self.assertFalse((self.root / "Packages/com.couchcat.demo").exists())
        code, out = cli(self.root, "new", "demo", "--tier", "3", "--depends", "beta")
        self.assertEqual(0, code, out)

    def test_nothing_may_depend_on_a_provider(self):
        import json as _json
        edit = self.root / "Packages/com.couchcat.alpha/package.json"
        data = _json.loads(edit.read_text(encoding="utf-8"))
        data["couchcat"]["tier"] = "provider"
        edit.write_text(_json.dumps(data), encoding="utf-8")
        code, out = cli(self.root, "new", "demo", "--tier", "3", "--depends", "alpha")
        self.assertEqual(2, code)
        self.assertIn("provider", out)
        self.assertFalse((self.root / "Packages/com.couchcat.demo").exists())

    def test_bad_names_and_existing_packages_are_refused(self):
        self.assertEqual(2, cli(self.root, "new", "Bad_Name", "--tier", "1")[0])
        self.assertEqual(2, cli(self.root, "new", "alpha", "--tier", "1")[0])
        self.assertEqual(2, cli(self.root, "new", "demo", "--tier", "1", "--depends", "ghost")[0])

    def test_add_playmode_fixes_a_package_without_one(self):
        base = "Packages/com.couchcat.beta"
        for path in (self.root / base / "Tests/PlayMode").glob("*"):
            path.unlink()
        (self.root / base / "Tests/PlayMode.meta").unlink()
        (self.root / base / "Tests/PlayMode").rmdir()
        def playmode_findings():
            return [f for f in run(self.root, all_fail_config(), unity_mm="6000.3") if f.check == "playmode-tests"]
        self.assertEqual(1, len(playmode_findings()))
        self.assertEqual(0, cli(self.root, "add-playmode", "beta")[0])
        self.assertEqual([], playmode_findings())


if __name__ == "__main__":
    unittest.main()
