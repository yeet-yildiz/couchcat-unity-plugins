import json
import subprocess
import sys
import unittest

from helpers import RepoTest, SCRIPTS, all_fail_config, edit_json, ids, write
import validate_packages as vp

ALPHA = "Packages/com.couchcat.alpha"
BETA = "Packages/com.couchcat.beta"


class Baseline(RepoTest):
    def test_good_fixture_has_no_findings_at_fail(self):
        self.assertClean(self.findings())

    def test_missing_package_json_is_an_error(self):
        (self.root / ALPHA / "package.json").unlink()
        (self.root / ALPHA / "package.json.meta").unlink()
        self.assertOnly("manifest", self.findings())

    def test_missing_meta_is_an_error(self):
        (self.root / ALPHA / "README.md.meta").unlink()
        self.assertOnly("meta", self.findings())

    def test_orphaned_meta_is_an_error(self):
        write(self.root, ALPHA + "/Stray.txt.meta", "fileFormatVersion: 2\n")
        self.assertOnly("meta", self.findings())

    def test_dependency_outside_the_repo_is_an_error(self):
        edit_json(self.root, BETA + "/package.json",
                  lambda d: d["dependencies"].update({"com.couchcat.ghost": "0.1.0"}))
        self.assertOnly("manifest", self.findings())


class Levels(RepoTest):
    """A check at 'warn' annotates and exits 0; at 'fail' it exits 1."""

    def _cli(self, level):
        config = all_fail_config()
        config["levels"]["R4-third-party"] = level
        edit_json(self.root, BETA + "/Runtime/CouchCat.Beta.asmdef", lambda d: d["references"].append("Mirror"))
        cfg = self.root / "checks.json"
        cfg.write_text(json.dumps(config), encoding="utf-8")
        return subprocess.run([sys.executable, str(SCRIPTS / "validate_packages.py"), "--root", str(self.root),
                               "--config", str(cfg)], capture_output=True, text=True)

    def test_fail_level_exits_1_with_an_error_annotation(self):
        result = self._cli("fail")
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("::error file=Packages/com.couchcat.beta/Runtime/CouchCat.Beta.asmdef", result.stdout)

    def test_warn_level_exits_0_with_a_warning_annotation(self):
        result = self._cli("warn")
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("::warning file=Packages/com.couchcat.beta/Runtime/CouchCat.Beta.asmdef", result.stdout)
        self.assertIn("[R4-third-party]", result.stdout)

    def test_warnings_are_grouped_per_file(self):
        findings = [vp.Finding("unguarded-invoke", "a.cs", n, "bare ?.Invoke(", "warn") for n in range(1, 13)]
        lines = vp.annotations(findings)
        self.assertEqual(1, len(lines))
        self.assertIn("12 findings (lines 1, 2", lines[0])

    def test_annotation_values_are_escaped(self):
        line = vp.annotations([vp.Finding("meta", "a,b:c.cs", 3, "x\ny", "fail")])[0]
        self.assertIn("file=a%2Cb%3Ac.cs,line=3", line)
        self.assertTrue(line.endswith("::x%0Ay"))

    def test_config_problems_are_errors(self):
        config = all_fail_config()
        config["levels"]["made-up"] = "fail"
        config["levels"]["find"] = "maybe"
        del config["levels"]["pr-size"]
        cfg = self.root / "checks.json"
        cfg.write_text(json.dumps(config), encoding="utf-8")
        result = subprocess.run([sys.executable, str(SCRIPTS / "validate_packages.py"), "--root", str(self.root),
                                 "--config", str(cfg)], capture_output=True, text=True)
        self.assertEqual(1, result.returncode)
        for text in ("unknown check id 'made-up'", "level of 'find'", "missing check id 'pr-size'"):
            self.assertIn(text, result.stdout)

    def test_the_real_config_is_valid(self):
        _, problems = vp.load_config(SCRIPTS.parent / "couchcat-checks.json")
        self.assertEqual([], problems)


if __name__ == "__main__":
    unittest.main()
