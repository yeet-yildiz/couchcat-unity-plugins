import unittest

from helpers import SCRIPTS  # noqa: F401  (puts the scripts folder on sys.path)
import cs_source as cs


class Strip(unittest.TestCase):
    def check(self, text, expected_visible, **kw):
        out = cs.strip(text, **kw)
        self.assertEqual(len(text), len(out))
        self.assertEqual(text.count("\n"), out.count("\n"))
        self.assertEqual(expected_visible, out.split())

    def test_line_comment(self):
        self.check("a // b c\nd", ["a", "d"])

    def test_block_comment_keeps_newlines(self):
        self.check("a /* x\ny */ b", ["a", "b"])

    def test_string_with_slashes(self):
        self.check('s = "a // b"; t', ["s", "=", ";", "t"])

    def test_verbatim_string_with_doubled_quote(self):
        self.check('s = @"x "" // y"; t', ["s", "=", ";", "t"])

    def test_char_literals(self):
        self.check("c = '\"'; d = '\\''; e", ["c", "=", ";", "d", "=", ";", "e"])

    def test_interpolated_string(self):
        self.check('s = $"{a} // b"; t', ["s", "=", ";", "t"])

    def test_escaped_quote_in_string(self):
        self.check(r's = "a \" // b"; t', ["s", "=", ";", "t"])

    def test_keep_strings_keeps_the_text_but_not_comments(self):
        out = cs.strip('x("Name") // gone', keep_strings=True)
        self.assertIn('"Name"', out)
        self.assertNotIn("gone", out)


class InterpolatedStrings(unittest.TestCase):
    def hits(self, text):
        return [line for line, _ in cs.scan(text, cs.TIME, None)]

    def test_nested_string_literals_in_a_hole_are_not_code(self):
        for text in ('var s = $"{Get("Time.time")}";',
                     'var s = $"{dict["Time.time"]}";',
                     'var s = $"{(ok ? "Time.time" : "b")}";',
                     'var s = $@"{Get("Time.time")} and {x}";',
                     'var s = $"{{Time.time}} {a}";'):
            with self.subTest(text):
                self.assertEqual([], self.hits(text))

    def test_code_after_the_string_is_still_scanned(self):
        self.assertEqual([1], self.hits('var s = $"{Get("x")}" + Time.time;'))

    def test_code_in_a_hole_is_not_blanked_away_by_a_later_quote(self):
        out = cs.strip('var s = $"a {x} b"; var t = "c";')
        self.assertEqual(['var', 's', '=', ';', 'var', 't', '=', ';'], out.split())

    def test_an_unterminated_hole_does_not_hang(self):
        self.assertEqual(len('var s = $"{abc'), len(cs.strip('var s = $"{abc')))


class Markers(unittest.TestCase):
    def test_same_line_needs_a_reason(self):
        self.assertTrue(cs.has_marker(["x(); // find: scene root lookup"], 1, "find"))
        self.assertFalse(cs.has_marker(["x(); // find:"], 1, "find"))
        self.assertFalse(cs.has_marker(["x(); // find:   "], 1, "find"))

    def test_comment_only_line_above(self):
        self.assertTrue(cs.has_marker(["// unguarded: reason", "E?.Invoke();"], 2, "unguarded"))

    def test_code_line_above_does_not_count(self):
        self.assertFalse(cs.has_marker(["a(); // unguarded: reason", "E?.Invoke();"], 2, "unguarded"))


class Patterns(unittest.TestCase):
    def hits(self, text, pattern, marker=None):
        return [line for line, _ in cs.scan(text, pattern, marker)]

    def test_find_matches_scene_lookups_only(self):
        self.assertEqual([1], self.hits("var a = Object.FindFirstObjectByType<X>();", cs.FIND))
        self.assertEqual([1], self.hits("GameObject.Find(\"x\");", cs.FIND))
        self.assertEqual([], self.hits("list.Find(x); FindProblems(e); AssetDatabase.FindAssets(q); t.Find(\"c\");", cs.FIND))

    def test_invoke_across_a_line_break_reports_the_first_line(self):
        self.assertEqual([2], self.hits("a\nChanged?\n    .Invoke(x);", cs.UNGUARDED_INVOKE))

    def test_a_marker_on_any_line_of_a_multiline_match_exempts_it(self):
        text = "Changed?\n    .Invoke(x); // unguarded: reason\n"
        self.assertEqual([], self.hits(text, cs.UNGUARDED_INVOKE, "unguarded"))
        self.assertEqual([1], self.hits("Changed?\n    .Invoke(x);\n", cs.UNGUARDED_INVOKE, "unguarded"))

    def test_a_marker_on_a_line_after_the_match_does_not_exempt_it(self):
        self.assertEqual([1], self.hits("Changed?\n    .Invoke(x);\ny(); // unguarded: reason\n",
                                        cs.UNGUARDED_INVOKE, "unguarded"))

    def test_time_settings_are_allowed_clocks_are_not(self):
        self.assertEqual([], self.hits("Time.timeScale = 0; Time.fixedDeltaTime = 0.02f;", cs.TIME))
        for clock in ("Time.time", "UnityEngine.Time.deltaTime", "Time.unscaledTimeAsDouble", "DateTime.UtcNow",
                      "new Stopwatch()", "Environment.TickCount64"):
            self.assertEqual([1], self.hits(f"var t = {clock};", cs.TIME), clock)

    def test_a_member_called_time_on_another_type_is_not_flagged(self):
        self.assertEqual([], self.hits("var t = clock.Time.time;", cs.TIME))

    def test_random(self):
        for text in ("Random.Range(0, 3)", "new System.Random(1)", "UnityEngine.Random.value", "Guid.NewGuid()"):
            self.assertEqual([1], self.hits(text, cs.RANDOM), text)
        self.assertEqual([], self.hits("rng.Range(0, 3); NetRandom.Next();", cs.RANDOM))

    def test_delays_and_repeating_invokes_are_scheduling_on_the_engine_clock(self):
        for text, pattern in (("Task.Delay(100)", cs.TIME), ("await Awaitable.WaitForSecondsAsync(1f)", cs.TIME),
                              ("System.Threading.Tasks.Task.Delay(5)", cs.TIME),
                              ("InvokeRepeating(\"Tick\", 1f, 1f)", cs.COROUTINE),
                              ("this.InvokeRepeating(nameof(Tick), 1f, 1f)", cs.COROUTINE)):
            self.assertEqual([1], self.hits(text, pattern), text)

    def test_similar_names_are_not_flagged(self):
        self.assertEqual([], self.hits("DelayedTask.Run(); MyTask.Delay(3); Awaitable.NextFrameAsync();", cs.TIME))
        self.assertEqual([], self.hits("InvokeRepeatingly(x); Invoke(\"A\", 1f);", cs.COROUTINE))

    def test_more_clocks_and_random_sources(self):
        for text, pattern in (("Random.Shared.Next()", cs.RANDOM), ("System.Random.Shared.Next()", cs.RANDOM),
                              ("RandomNumberGenerator.GetInt32(5)", cs.RANDOM), ("Thread.Sleep(5)", cs.TIME),
                              ("var f = Time.renderedFrameCount;", cs.TIME)):
            self.assertEqual([1], self.hits(text, pattern), text)

    def test_comments_and_strings_are_ignored(self):
        self.assertEqual([], self.hits('// Time.time\nvar s = "Random.Range(1,2)"; /* StartCoroutine(x) */', cs.TIME))
        self.assertEqual([], self.hits('var s = "Random.Range(1,2)";', cs.RANDOM))


class Scopes(unittest.TestCase):
    def at(self, text, marker="HERE"):
        return cs.Scopes(text).at(text.index(marker))[0]

    def declared(self, text):
        return [(d.name, d.path) for d in cs.Scopes(text).declarations if d.is_type]

    def test_block_namespaces_and_types(self):
        text = "namespace A.B { class C { void F() { X; } } Y; } Z;"
        self.assertEqual(("A", "B", "C"), self.at(text, "X"))
        self.assertEqual(("A", "B"), self.at(text, "Y"))
        self.assertEqual((), self.at(text, "Z"))

    def test_file_scoped_namespace(self):
        self.assertEqual(("A", "B", "S"), self.at("namespace A . B;\nrecord struct S { HERE; }"))

    def test_bodiless_record_does_not_name_the_next_block(self):
        self.assertEqual(("N",), self.at("namespace N { record R(int I); void F() { HERE; } }"))

    def test_a_constraint_does_not_rename_the_type(self):
        self.assertEqual(("C`2",), self.at("class C<T, U> where T : class where U : struct { HERE; }"))

    def test_a_generic_type_is_not_the_plain_one(self):
        self.assertEqual([("A", ()), ("A`1", ())], self.declared("class A { } class A<T> { }"))

    def test_verbatim_names(self):
        self.assertEqual([("C", ("A", "B"))], self.declared("namespace @A.@B { class @C { } }"))

    def test_namespace_segments_are_declared_in_their_parents(self):
        found = [(d.name, d.path) for d in cs.Scopes("namespace A.B { }").declarations]
        self.assertEqual([("A", ()), ("B", ("A",))], found)

    def test_public_and_nested(self):
        found = cs.Scopes("static public partial class A { public enum B { } } internal class C { } public sealed class D { }").declarations
        self.assertEqual([("A", True, False), ("B", True, True), ("C", False, False), ("D", True, False)],
                         [(d.name, d.is_public, d.in_type) for d in found])

    def test_usings_and_aliases(self):
        text = ("using A;\nusing static B.C;\nusing @D = E;\n"
                "namespace N { using global::F.G; using H; using I = J; using K = L; HERE; }\nnamespace M { THERE; }")
        scopes = cs.Scopes(text)
        self.assertEqual((("A",),), scopes.file_usings)
        self.assertEqual((("N",), (("F", "G"), ("H",)), ("D", "I", "K")), scopes.at(text.index("HERE")))
        self.assertEqual((("M",), (), ("D",)), scopes.at(text.index("THERE")))

    def test_blanking_directives_keeps_every_offset(self):
        self.assertEqual("a\n" + " " * 12 + "\nb # c", cs.blank_directives("a\n  #region X.\nb # c"))

    def test_a_region_name_is_not_code(self):
        self.assertEqual([("C", ())], self.declared("#region class Helpers {\nclass C { }\n#endregion"))

    def test_each_if_branch_starts_from_the_same_scope(self):
        text = "#if X\nnamespace A {\nONE;\n}\n#elif Y\nnamespace B {\nTWO;\n}\n  #else\nTHREE;\n  # endif\nnamespace C { FOUR; }"
        self.assertEqual([("A",), ("B",), (), ("C",)], [self.at(text, m) for m in ("ONE", "TWO", "THREE", "FOUR")])

    def test_branches_that_agree_keep_their_names(self):
        for text in ("#if X\nclass A : B {\n#else\nclass A {\n#endif\nHERE; }",
                     "#if X\nclass A : B\n#elif Y\nclass A : C\n#else\nclass A\n#endif\n{ HERE; }",
                     "class A\n#if X\n: B\n#endif\n{ HERE; }"):
            with self.subTest(text):
                self.assertEqual(("A",), self.at(text))

    def test_nothing_is_certain_after_branches_that_disagree(self):
        for opening in ("#if X\nnamespace A {\n#else\nnamespace B {\n#endif", "#if X\nnamespace A {\n#endif",
                        "#if X\n#else\nnamespace A {\n#endif", "#if X\nnamespace A\n#else\nnamespace B\n#endif\n{",
                        "namespace A\n#if X\n.B\n#endif\n{",
                        "#if X\nclass A\n#elif Y\nclass B\n#else\nclass B\n#endif\n{"):
            with self.subTest(opening):
                text = opening + "\nenum E { } }\nnamespace C { using D; using F = G; HERE; }"
                scopes = cs.Scopes(text)
                self.assertEqual((("?",), (), ()), scopes.at(text.index("HERE")))
                self.assertEqual([False, False], [d.is_certain for d in scopes.declarations if d.name in "EC"])
                self.assertEqual([True, True], [d.may_be_global for d in scopes.declarations if d.name in "EC"])

    def test_only_unconditional_declarations_and_usings_are_certain(self):
        text = "  #if X\nusing A;\nusing F = G;\nclass B { }\n  # endif\nclass C { }\nnamespace N {\n#if X\nusing D;\n#endif\nHERE; }"
        scopes = cs.Scopes(text)
        self.assertEqual((), scopes.file_usings)
        self.assertEqual((("N",), (), ()), scopes.at(text.index("HERE")))
        self.assertEqual([("B", False), ("C", True), ("N", True)], [(d.name, d.is_certain) for d in scopes.declarations])

    def test_unbalanced_source_does_not_crash(self):
        for text in ("}", "#endif", "#else", "#if X\n}", "class", "namespace A {", ""):
            with self.subTest(text):
                cs.Scopes(text).at(0)


if __name__ == "__main__":
    unittest.main()
