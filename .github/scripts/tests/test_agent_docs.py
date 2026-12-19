import re
import unittest

from helpers import SCRIPTS

REPO = SCRIPTS.parents[1]
RULE = re.compile(r"^- \*\*[A-Z]\d+\.\*\*")


class AgentDocs(unittest.TestCase):
    def test_agents_md_is_short_and_every_rule_links_its_source(self):
        text = (REPO / "AGENTS.md").read_text(encoding="utf-8")
        self.assertLess(len(text.splitlines()), 150)
        rules = [line for line in text.splitlines() if RULE.match(line)]
        self.assertGreater(len(rules), 20)
        for line in rules:
            self.assertIn("](", line, f"rule without a link: {line[:60]}")
            self.assertRegex(line, r"Source:|\*Checked by\*", f"rule without a source: {line[:60]}")

    def test_claude_md_imports_agents_md(self):
        self.assertEqual("@AGENTS.md", (REPO / "CLAUDE.md").read_text(encoding="utf-8").strip())

    def test_the_game_repo_template_covers_the_required_rules(self):
        text = (REPO / "docs/game-repo/AGENTS.md").read_text(encoding="utf-8")
        for needle in ("IGameClock", "NetRandom", "Find*", "SafeEvent", "ContentKey", "net owner", "IsAuthority"):
            self.assertIn(needle, text)
        self.assertNotIn("](../", text, "links in the template must be absolute: it is copied into another repo")

    def test_the_new_package_example_in_agents_md_passes_the_tier_rule(self):
        import json
        text = (REPO / "AGENTS.md").read_text(encoding="utf-8")
        m = re.search(r"new_package\.py new <name> --tier (\d) --depends (\w+)", text)
        self.assertIsNotNone(m)
        dep = json.loads((REPO / f"Packages/com.couchcat.{m.group(2)}/package.json").read_text(encoding="utf-8"))
        self.assertGreater(int(m.group(1)), dep["couchcat"]["tier"], "the documented example breaks R2")

    def test_the_game_template_does_not_tell_games_to_run_this_repos_test_scripts_on_their_project(self):
        text = (REPO / "docs/game-repo/AGENTS.md").read_text(encoding="utf-8")
        self.assertNotIn("point it at this project", text)

    def test_the_test_scripts_are_executable_in_git(self):
        import subprocess
        out = subprocess.run(["git", "ls-files", "-s", "scripts/run-tests.sh"], cwd=REPO, capture_output=True, text=True).stdout
        if out:  # not a git checkout in some environments
            self.assertTrue(out.startswith("100755"), out)

    def test_every_check_in_the_config_is_mentioned_in_agents_md(self):
        import validate_packages as vp
        text = (REPO / "AGENTS.md").read_text(encoding="utf-8")
        missing = [c for c in vp.CONFIGURABLE_CHECKS if f"`{c}`" not in text and c not in ("lockstep", "changelog", "unity-version")]
        self.assertEqual([], missing)


if __name__ == "__main__":
    unittest.main()
