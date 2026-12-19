import unittest

from helpers import RepoTest, write
import doc_links


class Slugs(unittest.TestCase):
    def test_slug_examples(self):
        self.assertEqual("1-players-igameplayer", doc_links.slug("1. Players: [`IGamePlayer`](x)"))
        self.assertEqual("open-questions", doc_links.slug("Open questions"))
        self.assertEqual("whats-new", doc_links.slug("What's new?"))

    def test_duplicate_headings_get_suffixes(self):
        self.assertEqual({"notes", "notes-1", "notes-2"}, doc_links.anchors("# Notes\n## Notes\n### Notes\n"))

    def test_explicit_anchors(self):
        self.assertIn("here", doc_links.anchors('<a name="here"></a>\n'))


class Links(RepoTest):
    def problems(self, exclude=None):
        return doc_links.check(self.root, exclude or [])

    def test_good_fixture_is_clean(self):
        self.assertEqual([], self.problems())

    def test_missing_file(self):
        write(self.root, "docs/A.md", "[x](missing.md)\n")
        self.assertEqual(1, len(self.problems()))

    def test_missing_anchor(self):
        write(self.root, "docs/A.md", "[x](README.md#nope)\n")
        self.assertIn("anchor '#nope'", self.problems()[0][2])

    def test_valid_anchor_with_code_and_a_link_in_the_heading(self):
        write(self.root, "docs/B.md", "## 1. Use [`IThing`](README.md)\n")
        write(self.root, "docs/A.md", "[x](B.md#1-use-ithing)\n[y](#top)\n\n# Top\n")
        self.assertEqual([], self.problems())

    def test_setext_headings_have_anchors(self):
        write(self.root, "docs/B.md", "Rules\n-----\n\ntext\n\nMore Rules\n=====\n")
        write(self.root, "docs/A.md", "[x](B.md#rules) [y](B.md#more-rules) [z](B.md#nope)\n")
        problems = self.problems()
        self.assertEqual(1, len(problems))
        self.assertIn("#nope", problems[0][2])

    def test_a_rule_after_a_blank_line_is_not_a_heading(self):
        write(self.root, "docs/B.md", "text\n\n---\n\nmore\n")
        write(self.root, "docs/A.md", "[x](B.md#text)\n")
        self.assertEqual(1, len(self.problems()))

    def test_single_quoted_and_parenthesised_titles_are_still_checked(self):
        write(self.root, "docs/A.md", "[a](gone.md 'title')\n[b](gone2.md (title))\n[c](README.md 'ok')\n")
        self.assertEqual(2, len(self.problems()))

    def test_both_targets_of_a_linked_image_are_checked(self):
        write(self.root, "docs/A.md", "[![badge](img-gone.svg)](target-gone.md)\n")
        messages = " ".join(p[2] for p in self.problems())
        self.assertIn("img-gone.svg", messages)
        self.assertIn("target-gone.md", messages)

    def test_a_valid_linked_image_is_clean(self):
        write(self.root, "docs/img.svg", "<svg/>")
        write(self.root, "docs/A.md", "[![badge](img.svg)](README.md)\n")
        self.assertEqual([], self.problems())

    def test_valid_markdown_that_is_not_a_broken_link(self):
        write(self.root, "docs/B.md", "# B\n")
        write(self.root, "docs/c.cs", "x\n")
        cases = ["[a](B.md?plain=1)", "[a](B.md#L10)", "[a](c.cs#L1-L3)", "[a][r]\n\n[r]: <B.md>",
                 "<!-- [a](gone.md) -->", "\\[not a link\\](gone.md)", "[a](mailto:x@y.z) [b](tel:1)", "<https://example.com>",
                 "[a](B.md 'T') [b](B.md (T)) [c]( B.md )", "[a](../docs/) [b](.)"]
        for text in cases:
            with self.subTest(text):
                write(self.root, "docs/A.md", text + "\n")
                self.assertEqual([], self.problems())

    def test_repo_url_to_a_missing_path_is_flagged(self):
        write(self.root, "docs/A.md", "[x](https://github.com/yeet-yildiz/couchcat-unity-plugins/blob/main/nope/Missing.md)\n")
        self.assertEqual(1, len(self.problems()))

    def test_repo_url_to_an_existing_path_is_fine(self):
        write(self.root, "docs/A.md", "[x](https://github.com/yeet-yildiz/couchcat-unity-plugins/blob/main/docs/README.md#setup)\n")
        self.assertEqual([], self.problems())

    def test_links_in_code_are_ignored(self):
        write(self.root, "docs/A.md", "```\n[x](missing.md)\n```\n\nUse `[y](missing.md)` here.\n")
        self.assertEqual([], self.problems())

    def test_other_urls_are_ignored(self):
        write(self.root, "docs/A.md", "[x](https://example.com/nope) [y](mailto:a@b.c)\n")
        self.assertEqual([], self.problems())

    def test_reference_style_definitions_are_checked(self):
        write(self.root, "docs/A.md", "[x][ref]\n\n[ref]: missing.md\n")
        self.assertEqual(1, len(self.problems()))

    def test_excluded_folders_are_skipped(self):
        write(self.root, "skipme/A.md", "[x](missing.md)\n")
        self.assertEqual(1, len(self.problems()))
        self.assertEqual([], self.problems(exclude=["skipme"]))

    def test_the_validator_reports_them_with_the_line(self):
        write(self.root, "docs/A.md", "text\n[x](missing.md)\n")
        found = [f for f in self.findings() if f.check == "doc-links"]
        self.assertEqual([2], [f.line for f in found])
        self.assertEqual("docs/A.md", found[0].path)


if __name__ == "__main__":
    unittest.main()
