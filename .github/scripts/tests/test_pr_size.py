import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

from helpers import SCRIPTS
import pr_size


class Classify(unittest.TestCase):
    def test_table(self):
        cases = {
            "Packages/com.couchcat.net/Runtime/A.cs.meta": None,
            "Packages/com.couchcat.net/Tests/Editor/A.cs": "tests",
            "Packages/com.couchcat.net/Tests/PlayMode/A.cs": "tests",
            "Packages/com.couchcat.net/Runtime/A.cs": "runtime",
            "Packages/com.couchcat.net/Editor/A.cs": "runtime",
            "Packages/com.couchcat.net/package.json": "runtime",
            "Packages/com.couchcat.net/README.md": "docs",
            "SYSTEMS.md": "docs",
            "docs/NETWORK-INTERFACES.md": "docs",
            ".github/scripts/a.py": "other",
            "scripts/run-tests.sh": "other",
        }
        for path, expected in cases.items():
            self.assertEqual(expected, pr_size.classify(path), path)


def git(root, *args):
    subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", *args], cwd=root, check=True,
                   capture_output=True, text=True)


class EndToEnd(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        git(self.root, "init", "-q")
        (self.root / "Packages/p/Runtime").mkdir(parents=True)
        (self.root / "Packages/p/Tests").mkdir(parents=True)
        (self.root / "README.md").write_text("hello\n")
        git(self.root, "add", "-A")
        git(self.root, "commit", "-q", "-m", "base")

    def run_size(self, runtime_lines, level):
        (self.root / ".github").mkdir(exist_ok=True)
        (self.root / ".github/couchcat-checks.json").write_text(
            json.dumps({"levels": {"pr-size": level}, "prSize": {"limit": 600}}))
        (self.root / "Packages/p/Runtime/Big.cs").write_text("x\n" * runtime_lines)
        (self.root / "Packages/p/Tests/T.cs").write_text("y\n" * 5000)
        (self.root / "Packages/p/Runtime/Big.cs.meta").write_text("m\n" * 99)
        git(self.root, "add", "-A")
        git(self.root, "commit", "-q", "-m", "change")
        return subprocess.run([sys.executable, str(SCRIPTS / "pr_size.py"), "--root", str(self.root),
                               "--base", "HEAD~1", "--head", "HEAD"], capture_output=True, text=True)

    def test_over_the_limit_warns_and_exits_0_at_warn(self):
        result = self.run_size(700, "warn")
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("::warning title=PR size::", result.stdout)
        self.assertIn("700 runtime + docs lines", result.stdout)

    def test_over_the_limit_fails_at_fail(self):
        result = self.run_size(700, "fail")
        self.assertEqual(1, result.returncode)
        self.assertIn("::error title=PR size::", result.stdout)

    def test_tests_and_meta_files_do_not_count(self):
        result = self.run_size(100, "fail")
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertNotIn("::", result.stdout)


if __name__ == "__main__":
    unittest.main()
