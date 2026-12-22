import contextlib
import io
import json
import unittest

from helpers import RepoTest
import make_ci_project


def run(*args):
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        code = make_ci_project.main(list(args))
    return code, out.getvalue()


class MakeCiProject(RepoTest):
    def manifest(self, project="out"):
        return json.loads((self.root / project / "Packages/manifest.json").read_text())

    def test_all_packages_are_added_and_testable_by_default(self):
        self.assertEqual(0, run("--root", str(self.root), "out", "6000.3.23f1")[0])
        manifest = self.manifest()
        self.assertEqual(["com.couchcat.alpha", "com.couchcat.beta"], manifest["testables"])
        self.assertEqual("1.6.0", manifest["dependencies"]["com.unity.test-framework"])
        self.assertIn("m_EditorVersion: 6000.3.23f1", (self.root / "out/ProjectSettings/ProjectVersion.txt").read_text())

    def test_a_project_dir_outside_the_repo_is_refused_and_nothing_is_written(self):
        outside = self.root.parent / "someone-elses-game"
        (outside / "Packages").mkdir(parents=True)
        (outside / "Packages/manifest.json").write_text('{"dependencies": {"x": "1"}}', encoding="utf-8")
        for target in (str(outside), "../someone-elses-game"):
            with self.subTest(target):
                code, out = run("--root", str(self.root), target, "6000.3.23f1")
                self.assertEqual(2, code)
                self.assertIn("outside this repo", out)
        self.assertEqual('{"dependencies": {"x": "1"}}', (outside / "Packages/manifest.json").read_text(encoding="utf-8"))

    def test_the_repo_root_is_refused_with_its_own_message(self):
        for target in (".", str(self.root)):
            with self.subTest(target):
                code, out = run("--root", str(self.root), target, "6000.3.23f1")
                self.assertEqual(2, code)
                self.assertIn("not the repo root", out)
                self.assertNotIn("outside this repo", out)
        self.assertFalse((self.root / "Packages/manifest.json").exists())

    def test_a_project_dir_in_the_packages_folder_is_refused_and_nothing_is_written(self):
        before = sorted(self.root.rglob("*"))
        for target in ("Packages", "Packages/com.couchcat.beta", "Packages/new", str(self.root / "Packages")):
            with self.subTest(target):
                code, out = run("--root", str(self.root), target, "6000.3.23f1")
                self.assertEqual(2, code)
                self.assertIn("can't be Packages/", out)
                self.assertEqual(before, sorted(self.root.rglob("*")))

    def test_only_adds_the_closure_and_tests_just_the_package(self):
        self.assertEqual(0, run("--root", str(self.root), "out", "6000.3.23f1", "--only", "com.couchcat.beta")[0])
        manifest = self.manifest()
        self.assertEqual(["com.couchcat.beta"], manifest["testables"])
        self.assertIn("com.couchcat.alpha", manifest["dependencies"])
        self.assertEqual("file:../../Packages/com.couchcat.beta", manifest["dependencies"]["com.couchcat.beta"])

    def test_only_a_package_without_dependencies_leaves_the_others_out(self):
        run("--root", str(self.root), "out", "6000.3.23f1", "--only", "com.couchcat.alpha")
        self.assertNotIn("com.couchcat.beta", self.manifest()["dependencies"])

    def test_an_unknown_package_exits_2(self):
        code, out = run("--root", str(self.root), "out", "6000.3.23f1", "--only", "com.couchcat.ghost")
        self.assertEqual(2, code)
        self.assertIn("unknown package", out)

    def test_list_prints_json(self):
        code, out = run("--root", str(self.root), "--list")
        self.assertEqual(0, code)
        self.assertEqual(["com.couchcat.alpha", "com.couchcat.beta"], json.loads(out))
        self.assertNotIn(" ", out.strip())


if __name__ == "__main__":
    unittest.main()
