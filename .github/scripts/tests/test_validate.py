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
        self.assertIn("manifest", ids(self.findings()))  # dependents also report the missing assembly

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

    def _cli_with_config(self, text):
        cfg = self.root / "checks.json"
        cfg.write_text(text, encoding="utf-8")
        return subprocess.run([sys.executable, str(SCRIPTS / "validate_packages.py"), "--root", str(self.root),
                               "--config", str(cfg)], capture_output=True, text=True)

    def test_malformed_config_shapes_are_reported_not_crashes(self):
        good = all_fail_config()
        shapes = {
            "levels is a list": {**good, "levels": []},
            "top level is an array": [],
            "docLinks is a list": {**good, "docLinks": []},
            "prSize is a string": {**good, "prSize": "big"},
        }
        for name, shape in shapes.items():
            with self.subTest(name):
                result = self._cli_with_config(json.dumps(shape))
                self.assertEqual(1, result.returncode, result.stdout + result.stderr)
                self.assertNotIn("Traceback", result.stderr)
                self.assertRegex(result.stdout, "must be an? (JSON )?object")

    def test_the_real_config_is_valid(self):
        _, problems = vp.load_config(SCRIPTS.parent / "couchcat-checks.json")
        self.assertEqual([], problems)


class DependencyRules(RepoTest):
    def _beta_depends_on(self, extra_ref=None):
        edit_json(self.root, BETA + "/Runtime/CouchCat.Beta.asmdef",
                  lambda d: d["references"].append(extra_ref) if extra_ref else None)

    # R1
    def test_r1_package_cycle(self):
        edit_json(self.root, ALPHA + "/package.json", lambda d: d["dependencies"].update({"com.couchcat.beta": "0.1.0"}))
        edit_json(self.root, ALPHA + "/package.json", lambda d: d["couchcat"].update({"tier": 2}))
        self.assertIn("R1-cycles", ids(self.findings()))

    def test_r1_assembly_cycle(self):
        edit_json(self.root, ALPHA + "/Runtime/CouchCat.Alpha.asmdef", lambda d: d["references"].append("CouchCat.Beta"))
        found = self.findings()
        self.assertIn("R1-cycles", ids(found))
        self.assertTrue(any("CouchCat.Alpha -> CouchCat.Beta -> CouchCat.Alpha" in f.msg for f in found))

    # R2
    def test_r2_missing_tier(self):
        edit_json(self.root, ALPHA + "/package.json", lambda d: d.pop("couchcat"))
        self.assertOnly("R2-tiers", self.findings())

    def test_r2_invalid_tier(self):
        edit_json(self.root, ALPHA + "/package.json", lambda d: d["couchcat"].update({"tier": "x"}))
        self.assertOnly("R2-tiers", self.findings())

    def test_r2_dependency_of_equal_tier(self):
        edit_json(self.root, BETA + "/package.json", lambda d: d["couchcat"].update({"tier": 1}))
        self.assertOnly("R2-tiers", self.findings())

    def test_r2_dependency_on_a_provider(self):
        edit_json(self.root, ALPHA + "/package.json", lambda d: d["couchcat"].update({"tier": "provider"}))
        self.assertOnly("R2-tiers", self.findings())

    def test_r2_provider_may_depend_on_lower_tiers(self):
        edit_json(self.root, BETA + "/package.json", lambda d: d["couchcat"].update({"tier": "provider"}))
        self.assertClean(self.findings())

    # R3
    def test_r3_undeclared_reference(self):
        edit_json(self.root, BETA + "/package.json", lambda d: d["dependencies"].clear())
        found = self.findings()
        self.assertOnly("R3-asmdef-deps", found)
        self.assertTrue(any("not in package.json dependencies" in f.msg for f in found))

    def test_r3_declared_but_unused(self):
        edit_json(self.root, BETA + "/Runtime/CouchCat.Beta.asmdef", lambda d: d["references"].clear())
        found = self.findings()
        self.assertOnly("R3-asmdef-deps", found)
        self.assertTrue(any("declares 'com.couchcat.alpha'" in f.msg for f in found))

    def test_r3_test_assembly_references_an_undeclared_package(self):
        edit_json(self.root, ALPHA + "/Tests/Editor/CouchCat.Alpha.Tests.asmdef",
                  lambda d: d["references"].append("CouchCat.Beta"))
        found = self.findings()
        self.assertTrue(any("does not declare" in f.msg for f in found), [f.msg for f in found])

    def test_r3_unknown_couchcat_reference(self):
        self._beta_depends_on("CouchCat.Ghost")
        self.assertOnly("R3-asmdef-deps", self.findings())

    def test_r3_guid_reference_resolves(self):
        guid = next(line.split(":")[1].strip() for line in
                    (self.root / ALPHA / "Runtime/CouchCat.Alpha.asmdef.meta").read_text().splitlines()
                    if line.startswith("guid:"))
        edit_json(self.root, BETA + "/Runtime/CouchCat.Beta.asmdef", lambda d: d.update({"references": ["GUID:" + guid]}))
        self.assertClean(self.findings())

    def test_r3_cs_file_outside_any_asmdef(self):
        write(self.root, ALPHA + "/Loose/Loose.cs", "class Loose {}\n")
        self.assertOnly("R3-asmdef-deps", self.findings())

    # R4
    def test_r4_mirror_reference_outside_the_mirror_package(self):
        self._beta_depends_on("Mirror")
        self.assertOnly("R4-third-party", self.findings())

    def test_r4_facepunch_reference_outside_a_steam_package(self):
        edit_json(self.root, BETA + "/Runtime/CouchCat.Beta.asmdef",
                  lambda d: d["precompiledReferences"].append("Facepunch.Steamworks.Win64.dll"))
        self.assertOnly("R4-third-party", self.findings())

    def test_r4_using_mirror_in_source(self):
        write(self.root, BETA + "/Runtime/UsesMirror.cs", "using Mirror;\nclass UsesMirror {}\n")
        self.assertOnly("R4-third-party", self.findings())

    def test_r4_using_mirror_in_a_comment_is_ignored(self):
        write(self.root, BETA + "/Runtime/Doc.cs", "// using Mirror;\nclass Doc {}\n")
        self.assertClean(self.findings())

    def test_r4_source_forms_that_name_mirror_or_steamworks(self):
        forms = ("global using Mirror;", "using static Mirror.NetworkServer;", "using NB = Mirror.NetworkBehaviour;",
                 "using Steamworks;", "class X : Mirror.NetworkBehaviour {}", "class X { global::Mirror.NetworkServer s; }",
                 "class X { void F() { Steamworks.SteamClient.Init(1); } }")
        for form in forms:
            with self.subTest(form):
                self.setUp()
                write(self.root, BETA + "/Runtime/Sneaky.cs", form + "\nclass Sneaky {}\n")
                self.assertOnly("R4-third-party", self.findings())

    def test_r4_a_namespace_that_merely_ends_in_mirror_is_fine(self):
        write(self.root, BETA + "/Runtime/Ok.cs",
              "namespace CouchCat.Net.Mirror { class Ok { string s = \"Mirror.X\"; // Mirror.Y\n } }\n")
        self.assertClean(self.findings())

    def test_r4_an_unknown_guid_reference_is_refused(self):
        self._beta_depends_on("GUID:30817c1a0e6d646d99c048fc403f5979")
        found = self.findings()
        self.assertOnly("R4-third-party", found)
        self.assertIn("allowedGuids", found[0].msg)

    def test_r4_an_allow_listed_guid_is_accepted(self):
        self._beta_depends_on("GUID:30817c1a0e6d646d99c048fc403f5979")
        config = all_fail_config()
        config["allowedGuids"] = {"30817C1A0E6D646D99C048FC403F5979": "Mirror"}
        self.assertClean(self.findings(config))

    def test_r4_a_guid_of_a_repo_assembly_is_fine(self):
        import re
        meta = (self.root / ALPHA / "Runtime/CouchCat.Alpha.asmdef.meta").read_text(encoding="utf-8")
        guid = re.search(r"guid:\s*(\w+)", meta).group(1)
        self._beta_depends_on(f"GUID:{guid}")
        self.assertNotIn("R4-third-party", ids(self.findings()))

    def test_r4_guid_references_are_allowed_in_the_provider_packages(self):
        for name in ("com.couchcat.net.mirror", "com.couchcat.platform.steam"):
            base = f"Packages/{name}"
            write(self.root, base + "/package.json", json.dumps(
                {"name": name, "version": "0.1.0", "unity": "6000.3", "displayName": "x",
                 "dependencies": {}, "couchcat": {"tier": "provider"}}))
            write(self.root, base + "/CHANGELOG.md", "## [Unreleased]\n")
            write(self.root, base + "/Runtime/P.asmdef", json.dumps(
                {"name": "P." + name[-6:], "references": ["GUID:30817c1a0e6d646d99c048fc403f5979"]}))
            write(self.root, base + "/Runtime/P.cs", "class P {}\n")
        found = [f for f in self.findings() if f.check == "R4-third-party"]
        self.assertEqual([], [vp.format_finding(f) for f in found])

    def test_r4_a_using_after_another_statement_on_the_same_line(self):
        write(self.root, BETA + "/Runtime/OneLine.cs", "using System; using Mirror; class OneLine {}\n")
        self.assertOnly("R4-third-party", self.findings())

    def test_r4_a_type_of_our_own_named_mirror_is_fine(self):
        write(self.root, "Packages/com.couchcat.beta/Runtime/Mirror.cs",
              "public enum Mirror { Horizontal, Vertical }\nclass Use { Mirror m = Mirror.Horizontal; }\n")
        self.assertClean(self.findings())

    REAL = "class Use { void F() { Steamworks.SteamClient.Init(0); } }"  # Facepunch, unless something of ours comes first

    def _r4(self, *sources, **files):
        """The files R4 reports when these sources are added to beta's runtime (or `files`, by path in beta)."""
        self.setUp()
        files = {**{f"Runtime/File{i}.cs": text for i, text in enumerate(sources)}, **files}
        for rel, text in files.items():
            write(self.root, f"{BETA}/{rel}", text + "\n")
        found = self.findings()
        self.assertLessEqual(ids(found), {"R4-third-party"}, [vp.format_finding(f) for f in found])
        return [(f.path[len(BETA) + 1:], f.line) for f in found]

    # The expectations below were checked with Unity 6000.3's C# compiler and a DLL that has a Steamworks namespace.

    def test_r4_reports_what_binds_to_the_real_namespace(self):
        ui = "namespace CouchCat.Beta.Ui { public enum Steamworks { A } }"
        net = "namespace CouchCat.Beta.Net { %s }"
        for name, sources in {
            "own type in a sibling namespace": (ui, net % self.REAL),
            "own type nested in another type": ("class Outer { enum Steamworks { A } }", self.REAL),
            "own type imported at the top of the file": (ui, "using CouchCat.Beta.Ui; " + net % self.REAL),
            "own type imported by another namespace block": (
                ui, "namespace CouchCat.Beta.Net { using CouchCat.Beta.Ui; } " + net % self.REAL),
            "a using imports types, not namespaces": (
                "namespace CouchCat.Steamworks { }", "namespace Beta { using CouchCat; " + self.REAL + " }"),
            "own generic type": ("class Steamworks<T> { }", self.REAL),
            "own type in the generic type of the same name": ("class Use { enum Steamworks { A } }",
                                                              self.REAL.replace("class Use", "class Use<T>")),
            "own type only in some builds": ("#if X\nenum Steamworks { A }\n#endif", self.REAL),
            "own type under a namespace that depends on #if": (
                "#if X\nnamespace CouchCat.A\n#else\nnamespace CouchCat.B\n#endif\n{ enum Steamworks { A } }", net % self.REAL),
            "own type under a namespace that only #else opens": (
                "#if X\n#else\nnamespace A {\n#endif\nenum Steamworks { A }\n#if X\n#else\n}\n#endif", self.REAL),
            "global:: with an alias": (ui, "using Steamworks = CouchCat.Beta.Ui.Steamworks; "
                                       + self.REAL.replace("Steamworks", "global::Steamworks")),
            "a verbatim member name": ("", self.REAL.replace("SteamClient", "@SteamClient")),
            "in a range": ("", "class Use { object F(int[] a) => a[..Steamworks.SteamClient.Count]; }"),
            "in the target of an alias, next to a using": (
                ui, net % "using CouchCat.Beta.Ui; using @L = System.Lazy<Steamworks.SteamClient>;"),
            "in the target of an alias, next to an alias": (
                ui, "using Steamworks = CouchCat.Beta.Ui.Steamworks; using L = System.Lazy<Steamworks.SteamClient>;"),
            "in the target of using static, next to an alias": (
                ui, net % ("using Steamworks = CouchCat.Beta.Ui.Steamworks; using static System.Lazy<Steamworks.SteamClient>;")),
            "a region is not a declaration": ("#region enum Steamworks\n#endregion", self.REAL),
            "global:: with a namespaced type": (
                "namespace CouchCat.Beta { enum Steamworks { A } }",
                "namespace CouchCat.Beta { " + self.REAL.replace("Steamworks", "global::Steamworks") + " }"),
        }.items():
            with self.subTest(name):
                self.assertEqual([("Runtime/File1.cs", 1)], self._r4(*sources))

    def test_r4_ignores_the_text_of_preprocessor_lines(self):
        for line in ("#region Joins a lobby.", "  # warning Clean this up."):
            with self.subTest(line):
                self.assertEqual([("Runtime/File0.cs", 2)], self._r4(line + "\nSteamworks.SteamClient c;"))
        self.assertEqual([], self._r4("#region Mirror.Something\n#endregion"))

    def test_r4_reports_every_spelling_of_global(self):
        for alias in ("global::", "global :: ", "global::/*x*/", "global::@"):
            with self.subTest(alias):
                use = self.REAL.replace("Steamworks", alias + "Steamworks")
                self.assertEqual([("Runtime/File0.cs", 2)],
                                 self._r4("namespace CouchCat.Beta { enum Steamworks { A }\n" + use + " }"))
                self.assertEqual([("Runtime/File0.cs", 1)], self._r4(f"using {alias}Steamworks;"))

    def test_r4_a_top_level_namespace_adds_to_the_real_one(self):
        for decoy in ("namespace Steamworks { }", "namespace Steamworks.Decoy { }", "namespace @Steamworks { }",
                      "#if X\nnamespace Steamworks { }\n#endif",
                      "#if X\nnamespace Steamworks\n#else\nnamespace Steamworks\n#endif\n{ }",
                      "#if X\nnamespace A {\n#endif\nnamespace Steamworks { }"):
            with self.subTest(decoy):
                line = decoy.count("\n", 0, decoy.index("Steamworks")) + 1
                found = self._r4(decoy, self.REAL)
                self.assertIn(("Runtime/File0.cs", line), found)
                self.assertIn(("Runtime/File1.cs", 1), found)

    def test_r4_accepts_our_own_types_and_namespaces(self):
        ui = "namespace CouchCat.Beta.Ui { enum Mirror { H } }"
        use = "class Use { object o = Mirror.H; }"
        net = "namespace CouchCat.Beta.Net { %s }"
        for name, sources in {
            "same namespace": (ui, "namespace CouchCat.Beta.Ui { " + use + " }"),
            "enclosing namespace": ("namespace CouchCat.Beta { enum Mirror { H } }", net % use),
            "file-scoped namespaces": ("namespace CouchCat.Beta;\nenum Mirror { H }", "namespace CouchCat.Beta.Net;\n" + use),
            "enclosing type": ("class Outer { enum Mirror { H } " + use + " }",),
            "other part of a partial type": ("partial class Use { enum Mirror { H } }", "partial " + use),
            "global namespace": ("enum Mirror { H }", net % use),
            "global:: with a type in the global namespace": ("enum Mirror { H }", net % use.replace("Mirror", "global::Mirror")),
            "namespace that ends in Mirror": ("namespace CouchCat.Mirror { enum H { } }", net % use),
            "using inside the namespace": (ui, net % ("using CouchCat.Beta.Ui; " + use)),
            "using at the top of the file": (ui, "using CouchCat.Beta.Ui;\n" + net % use),
            "after an #if whose branches agree": (
                "#if X\nclass C : B {\n#else\nclass C {\n#endif\n}\n" + ui, "namespace CouchCat.Beta.Ui { " + use + " }"),
            "alias at the top of the file": (ui, "using Mirror = CouchCat.Beta.Ui.Mirror;\n" + net % use),
            "alias inside the namespace": (ui, net % ("using Mirror = CouchCat.Beta.Ui.Mirror; " + use)),
            "first of two usings": (ui, net % ("using CouchCat.Beta.Ui; using System; " + use)),
            "more of the name": (ui, net % use.replace("Mirror", "Ui.Mirror")),
            "more of the name, on two lines": (ui, net % use.replace("Mirror", "Ui.\n  Mirror")),
            "a member through this": (ui, net % "class Use { Ui.Mirror Mirror; string F() => this.Mirror.ToString(); }"),
        }.items():
            with self.subTest(name):
                self.assertEqual([], self._r4(*sources))

    def test_r4_an_own_steamworks_shadows_the_real_one_from_inside_a_namespace(self):
        use = "class Use { object o = Steamworks.A; }"
        self.assertEqual([], self._r4("namespace CouchCat.Beta.Ui { enum Steamworks { A } }",
                                      "namespace CouchCat.Beta.Net { using CouchCat.Beta.Ui; " + use + " }"))

    def test_r4_own_types_of_other_assemblies(self):
        def lines(access, declared, used):
            return self._r4(**{declared + "/Decl.cs": f"namespace CouchCat.Beta {{ {access} enum Steamworks {{ A }} }}",
                               used + "/Use.cs": "namespace CouchCat.Beta { " + self.REAL + " }"})
        self.assertEqual([], lines("public", "Runtime", "Tests/Editor"))
        self.assertEqual([("Tests/Editor/Use.cs", 1)], lines("internal", "Runtime", "Tests/Editor"))
        self.assertEqual([("Runtime/Use.cs", 1)], lines("public", "Tests/Editor", "Runtime"))
        # Inside a type, `public` is not enough: here the type around it is internal.
        self.assertEqual([("Tests/Editor/Use.cs", 1)], self._r4(**{
            "Runtime/Decl.cs": "class Use { public enum Steamworks { A } }",
            "Tests/Editor/Use.cs": self.REAL}))

    def test_r4_an_asmref_puts_a_file_in_the_assembly_it_names(self):
        def lines(reference):
            return self._r4(**{"Runtime/Decl.cs": "namespace CouchCat.Beta { enum Steamworks { A } }",
                               "Tests/Editor/Ref/Ref.asmref": reference if isinstance(reference, str) else json.dumps(reference),
                               "Tests/Editor/Ref/Use.cs": "namespace CouchCat.Beta { " + self.REAL + " }"})
        self.assertEqual([], lines({"reference": "CouchCat.Beta"}))
        self.assertEqual([("Tests/Editor/Ref/Use.cs", 1)], lines({"reference": "Somebody.Else"}))
        self.assertEqual([("Tests/Editor/Ref/Use.cs", 1)], lines([]))
        self.assertEqual([("Tests/Editor/Ref/Use.cs", 1)], lines("{ not json"))

    def test_r4_asmrefs_to_different_foreign_assemblies_do_not_share_types(self):
        self.assertEqual([("Runtime/B/Use.cs", 1)], self._r4(**{
            "Runtime/A/A.asmref": json.dumps({"reference": "Somebody.Else"}),
            "Runtime/A/Decl.cs": "enum Steamworks { A }\nclass Use { object o = Steamworks.A; }",
            "Runtime/B/B.asmref": json.dumps({"reference": "Another.One"}),
            "Runtime/B/Use.cs": self.REAL}))

    def test_r4_reports_the_target_of_an_alias(self):
        for using in ("using M = Mirror;", "using @M = Mirror;", "using @M = Mirror.NetworkBehaviour;", "using Mirror = Mirror.NetworkBehaviour;"):
            with self.subTest(using):
                self.assertEqual([("Runtime/File0.cs", 2)], self._r4("using System;\n" + using))

    def test_r4_says_how_to_name_an_own_type_it_cannot_see(self):
        write(self.root, BETA + "/Runtime/Base.cs", "class Base { protected enum Mirror { H } }\n")
        write(self.root, BETA + "/Runtime/Derived.cs", "class Derived : Base { object o = Mirror.H; object p = Base.Mirror.H; }\n")
        found = self.findings()
        self.assertOnly("R4-third-party", found)
        self.assertIn("If you mean your own Mirror, write more of its name", found[0].msg)
        write(self.root, BETA + "/Runtime/Derived.cs", "class Derived : Base { object p = Base.Mirror.H; object q = Steamworks.X; }\n")
        found = self.findings()
        self.assertOnly("R4-third-party", found)
        self.assertNotIn("If you mean your own", found[0].msg)  # there is no Steamworks of ours
        write(self.root, BETA + "/Runtime/Decoy.cs", "namespace Steamworks { }\n")
        for finding in self.findings():
            self.assertNotIn("If you mean your own", finding.msg)  # nor is this one: it is part of the real one

    def test_r4_a_type_named_mirror_does_not_hide_a_using(self):
        write(self.root, "Packages/com.couchcat.beta/Runtime/Mirror.cs", "public enum Mirror { A }\n")
        write(self.root, "Packages/com.couchcat.beta/Runtime/Sneaky.cs", "using Mirror;\nclass Sneaky {}\n")
        self.assertOnly("R4-third-party", self.findings())

    def test_r4_the_unity_test_runner_guids_are_accepted(self):
        for guid in ("GUID:27619889b8ba8c24980f49ee34dbb44a", "GUID:0acc523941302664db1f4e527237feb3"):
            with self.subTest(guid):
                self.setUp()
                self._beta_depends_on(guid)
                config = vp.load_config(SCRIPTS.parent / "couchcat-checks.json")[0]
                self.assertNotIn("R4-third-party", ids(self.findings(config)))

    def test_r4_mirror_and_facepunch_are_allowed_in_their_packages(self):
        for name, ref in (("com.couchcat.net.mirror", "Mirror"), ("com.couchcat.platform.steam", "Facepunch.Steamworks.Win64.dll")):
            base = f"Packages/{name}"
            edit = ({"references": [ref]} if ref == "Mirror" else {"precompiledReferences": [ref]})
            write(self.root, base + "/package.json", json.dumps(
                {"name": name, "version": "0.1.0", "unity": "6000.3", "displayName": "x",
                 "dependencies": {}, "couchcat": {"tier": "provider"}}))
            write(self.root, base + "/CHANGELOG.md", "## [Unreleased]\n")
            write(self.root, base + "/Runtime/Provider.asmdef", json.dumps({"name": "Provider." + ref[:3], **edit}))
            write(self.root, base + "/Runtime/Provider.cs", "using " + ("Mirror" if ref == "Mirror" else "Steamworks") + ";\nclass P {}\n")
        found = [f for f in self.findings() if f.check == "R4-third-party"]
        self.assertEqual([], [vp.format_finding(f) for f in found])


class InternalsVisibleTo(RepoTest):
    def _ivt(self, name, rel="/Runtime/AssemblyInfo.cs", prefix=""):
        path = self.root / (ALPHA + rel)
        path.write_text(path.read_text() + prefix + f'[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("{name}")]\n',
                        encoding="utf-8")

    def test_foreign_assembly_is_flagged(self):
        self._ivt("Somebody.Else")
        found = self.findings()
        self.assertOnly("internals-visible-to", found)
        self.assertEqual(5, found[0].line)

    def test_public_key_suffix_is_ignored(self):
        self._ivt("Somebody.Else, PublicKey=0024")
        self.assertOnly("internals-visible-to", self.findings())

    def test_allow_listed_assembly_is_fine(self):
        self._ivt("Somebody.Else")
        edit_json(self.root, ALPHA + "/package.json", lambda d: d["couchcat"].update({"internalsVisibleTo": ["Somebody.Else"]}))
        self.assertClean(self.findings())

    def test_own_tests_and_editor_assemblies_are_fine(self):
        self._ivt("CouchCat.Alpha.Tests")
        self._ivt("CouchCat.Alpha.PlayModeTests")
        self.assertClean(self.findings())

    def test_another_packages_test_assembly_is_not_fine(self):
        self._ivt("CouchCat.Beta.Tests")
        self.assertOnly("internals-visible-to", self.findings())

    def test_a_commented_out_attribute_is_ignored(self):
        self._ivt("Somebody.Else", prefix="// ")
        self.assertClean(self.findings())


def runtime_file(self, package, name, body):
    return write(self.root, f"Packages/com.couchcat.{package}/Runtime/{name}", body)


class CodePatterns(RepoTest):
    def run_findings(self, **kw):
        return self.findings(all_fail_config(timeSourcePackages=kw.pop("sources", [])))

    # unguarded-invoke
    def test_unguarded_invoke_is_flagged_with_its_line(self):
        runtime_file(self, "beta", "Bad.cs", "using System;\nclass Bad {\n  event Action E;\n  void F() { E?.Invoke(); }\n}\n")
        found = self.run_findings()
        self.assertOnly("unguarded-invoke", found)
        self.assertEqual(4, found[0].line)

    def test_the_message_does_not_send_other_packages_to_the_internal_safeevents(self):
        runtime_file(self, "beta", "Bad.cs", "class Bad { void F() { E?.Invoke(); } }\n")
        message = self.run_findings()[0].msg
        self.assertNotIn("SafeEvents", message)
        self.assertIn("SafeEvent<T> from com.couchcat.core", message)
        self.assertIn("// unguarded:", message)

    def test_marker_on_the_same_line_or_the_line_above_is_fine(self):
        runtime_file(self, "beta", "A.cs", "class A { void F() { E?.Invoke(); // unguarded: only one subscriber\n } }\n")
        runtime_file(self, "beta", "B.cs", "class B {\n  // unguarded: only one subscriber\n  void F() { E?.Invoke(); }\n}\n")
        self.assertClean(self.run_findings())

    def test_invoke_in_a_string_or_comment_is_ignored(self):
        runtime_file(self, "beta", "C.cs", 'class C { string s = "E?.Invoke()"; /* E?.Invoke() */ }\n')
        self.assertClean(self.run_findings())

    def test_tests_runtime_folder_is_not_scanned(self):
        write(self.root, BETA + "/Tests/Runtime/Support.asmdef", '{"name": "CouchCat.Beta.TestSupport"}')
        write(self.root, BETA + "/Tests/Runtime/Support.cs", "class S { void F() { E?.Invoke(); } }\n")
        self.assertClean(self.run_findings())

    def test_invoke_split_over_two_lines_is_flagged_at_the_first(self):
        runtime_file(self, "beta", "D.cs", "class D {\n  void F() { Changed?\n     .Invoke(); }\n}\n")
        found = self.run_findings()
        self.assertEqual([2], [f.line for f in found])

    # find
    def test_find_object_of_type_is_flagged_unless_marked(self):
        runtime_file(self, "beta", "F.cs", "class F { void A() { Object.FindObjectOfType<F>(); } }\n")
        self.assertOnly("find", self.run_findings())
        runtime_file(self, "beta", "F.cs", "class F { void A() { Object.FindObjectOfType<F>(); // find: editor tool\n } }\n")
        self.assertClean(self.run_findings())

    def test_unrelated_find_methods_are_fine(self):
        runtime_file(self, "beta", "G.cs", "class G { void A() { list.Find(x); FindProblems(e); } }\n")
        self.assertClean(self.run_findings())

    # determinism
    def test_deterministic_package_rejects_random_even_with_a_marker(self):
        runtime_file(self, "alpha", "R.cs", "class R { int A() => UnityEngine.Random.Range(0, 3); // time-source: nope\n }\n")
        self.assertOnly("determinism", self.run_findings())

    def test_deterministic_package_rejects_clocks_and_coroutines(self):
        runtime_file(self, "alpha", "T.cs", "class T { float A() => Time.time; void B() { StartCoroutine(null); } }\n")
        self.assertEqual(2, len([f for f in self.run_findings() if f.check == "determinism"]))

    def test_time_settings_are_allowed_in_a_deterministic_package(self):
        runtime_file(self, "alpha", "S.cs", "class S { void A() { Time.timeScale = 0; Time.fixedDeltaTime = 0.02f; } }\n")
        self.assertClean(self.run_findings())

    def test_time_source_package_needs_the_marker(self):
        runtime_file(self, "beta", "Clock.cs", "class Clock { double Now => Time.unscaledTimeAsDouble; }\n")
        self.assertOnly("determinism", self.run_findings(sources=["com.couchcat.beta"]))
        runtime_file(self, "beta", "Clock.cs",
                     "class Clock { double Now => Time.unscaledTimeAsDouble; // time-source: real time by design\n }\n")
        self.assertClean(self.run_findings(sources=["com.couchcat.beta"]))

    def test_deterministic_package_rejects_delays_and_repeating_invokes(self):
        edit_json(self.root, BETA + "/package.json", lambda d: d["couchcat"].update({"deterministic": True}))
        runtime_file(self, "beta", "Slow.cs",
                     "class Slow {\n  async void A() { await System.Threading.Tasks.Task.Delay(5); }\n"
                     "  async void B() { await Awaitable.WaitForSecondsAsync(1f); }\n"
                     "  void C() { InvokeRepeating(\"X\", 1f, 1f); }\n}\n")
        found = [f for f in self.run_findings() if f.check == "determinism"]
        self.assertEqual([2, 3, 4], sorted(f.line for f in found))

    def test_other_packages_are_not_scanned_for_determinism(self):
        runtime_file(self, "beta", "Free.cs", "class Free { float A() => Time.time + UnityEngine.Random.value; }\n")
        self.assertClean(self.run_findings())


class MetaGuids(RepoTest):
    def test_a_copied_meta_is_caught_across_packages(self):
        import re
        src = self.root / ALPHA / "Runtime/CouchCat.Alpha.asmdef.meta"
        write(self.root, BETA + "/Runtime/Copy.cs", "class Copy {}\n")
        meta = self.root / BETA / "Runtime/Copy.cs.meta"
        meta.write_text(src.read_text(encoding="utf-8"), encoding="utf-8", newline="\n")
        found = [f for f in self.findings() if f.check == "meta"]
        self.assertEqual(1, len(found), [vp.format_finding(f) for f in found])
        self.assertIn("same guid", found[0].msg)

    def test_unique_guids_are_clean(self):
        self.assertClean(self.findings())

    def test_a_duplicate_inside_an_ignored_folder_is_not_reported(self):
        src = (self.root / ALPHA / "Runtime/CouchCat.Alpha.asmdef.meta").read_text(encoding="utf-8")
        (self.root / BETA / "Samples~").mkdir()
        (self.root / BETA / "Samples~/Dup.cs.meta").write_text(src, encoding="utf-8", newline="\n")
        self.assertClean(self.findings())


class AllowedGuidsConfig(RepoTest):
    def test_the_real_config_lists_the_unity_test_assemblies(self):
        config, problems = vp.load_config(SCRIPTS.parent / "couchcat-checks.json")
        self.assertEqual([], problems)
        self.assertIn("0acc523941302664db1f4e527237feb3", config["allowedGuids"])

    def test_an_input_system_reference_by_guid_passes_r4(self):
        config, _ = vp.load_config(SCRIPTS.parent / "couchcat-checks.json")
        edit_json(self.root, BETA + "/Runtime/CouchCat.Beta.asmdef",
                  lambda d: d["references"].append("GUID:75469ad4d38634e559750d17036d5f7c"))
        self.assertNotIn("R4-third-party", ids(self.findings(config)))

    def test_a_list_is_rejected(self):
        config = all_fail_config()
        config["allowedGuids"] = ["abc"]
        path = self.root / "c.json"
        path.write_text(json.dumps(config), encoding="utf-8")
        _, problems = vp.load_config(path)
        self.assertTrue(any("allowedGuids" in p for p in problems))


class IgnoredFolders(RepoTest):
    """Samples~, Documentation~ and hidden folders are never compiled by Unity, so they are never checked."""

    def _sample(self, folder):
        rel = f"{BETA}/{folder}/Demo/Sample.asmdef"
        write(self.root, rel, json.dumps({"name": "CouchCat.Alpha", "references": ["Mirror"]}))

    def test_a_sample_assembly_is_not_indexed_or_checked(self):
        for folder in ("Samples~", "Documentation~", ".hidden"):
            with self.subTest(folder):
                self.setUp()
                self._sample(folder)
                self.assertClean(self.findings())

    def test_a_sample_with_the_same_name_does_not_replace_the_real_assembly(self):
        self._sample("Samples~")
        ctx = vp.Context(self.root, all_fail_config(), "6000.3", None)
        index = vp.Index(ctx, sorted((self.root / "Packages").iterdir()))
        self.assertEqual("com.couchcat.alpha", index.asmdefs["CouchCat.Alpha"].package)


class PlayModePresence(RepoTest):
    def _only_playmode(self):
        return [f for f in self.findings() if f.check == "playmode-tests"]

    def _drop_playmode(self):
        base = self.root / BETA / "Tests"
        for path in (base / "PlayMode").glob("*"):
            path.unlink()
        (base / "PlayMode").rmdir()
        (base / "PlayMode.meta").unlink()

    def test_testcase_and_testcasesource_count_as_tests(self):
        for attribute in ("[TestCase(1)]", "[TestCaseSource(nameof(Cases))]", "[NUnit.Framework.TestCase(2)]",
                          "[Theory]", "[Test, Category(\"x\")]", "[UnityTest]"):
            with self.subTest(attribute):
                (self.root / BETA / "Tests/PlayMode/BetaPlayModeTests.cs").write_text(
                    f"class T {{ {attribute} public void F(int x) {{}} }}\n", encoding="utf-8")
                self.assertEqual([], self._only_playmode())

    def test_a_class_named_like_an_attribute_is_not_a_test(self):
        (self.root / BETA / "Tests/PlayMode/BetaPlayModeTests.cs").write_text(
            "class T { [Testable] public void F() {} [Tests.Helper] public void G() {} }\n", encoding="utf-8")
        self.assertEqual(1, len(self._only_playmode()))

    def test_a_package_without_a_playmode_assembly_is_flagged(self):
        self._drop_playmode()
        self.assertEqual(1, len(self._only_playmode()))

    def test_an_editor_only_test_assembly_does_not_count(self):
        edit_json(self.root, BETA + "/Tests/PlayMode/CouchCat.Beta.PlayModeTests.asmdef",
                  lambda d: d.update({"includePlatforms": ["Editor"]}))
        self.assertEqual(1, len(self._only_playmode()))

    def test_an_assembly_without_the_test_runner_does_not_count(self):
        edit_json(self.root, BETA + "/Tests/PlayMode/CouchCat.Beta.PlayModeTests.asmdef",
                  lambda d: d["references"].remove("UnityEngine.TestRunner"))
        self.assertEqual(1, len(self._only_playmode()))

    def test_the_test_runner_may_be_referenced_by_guid(self):
        # the Unity inspector writes references as GUIDs, upper or lower case
        for guid in ("GUID:27619889b8ba8c24980f49ee34dbb44a", "GUID:27619889B8BA8C24980F49EE34DBB44A"):
            with self.subTest(guid):
                self.setUp()
                edit_json(self.root, BETA + "/Tests/PlayMode/CouchCat.Beta.PlayModeTests.asmdef",
                          lambda d: d.update({"references": [guid if r == "UnityEngine.TestRunner" else r
                                                             for r in d["references"]]}))
                self.assertEqual([], self._only_playmode())

    def test_an_assembly_without_any_test_does_not_count(self):
        (self.root / BETA / "Tests/PlayMode/BetaPlayModeTests.cs").write_text("class Empty {}\n", encoding="utf-8")
        self.assertEqual(1, len(self._only_playmode()))

    def test_a_package_without_runtime_code_needs_no_playmode_tests(self):
        self._drop_playmode()
        for path in (self.root / BETA / "Runtime").glob("*.cs*"):
            path.unlink()
        self.assertEqual([], self._only_playmode())


class ReleaseRules(RepoTest):
    # lockstep
    def test_version_mismatch(self):
        edit_json(self.root, BETA + "/package.json", lambda d: d.update({"version": "0.2.0"}))
        found = self.findings()
        self.assertIn("lockstep", ids(found))

    def test_dependency_version_mismatch(self):
        edit_json(self.root, BETA + "/package.json", lambda d: d["dependencies"].update({"com.couchcat.alpha": "0.0.9"}))
        found = self.findings()
        self.assertOnly("lockstep", found)
        self.assertIn("repo version is 0.1.0", found[0].msg)

    # changelog
    def test_missing_changelog(self):
        (self.root / ALPHA / "CHANGELOG.md").unlink()
        (self.root / ALPHA / "CHANGELOG.md.meta").unlink()
        self.assertOnly("changelog", self.findings())

    def test_changelog_without_a_matching_heading(self):
        (self.root / ALPHA / "CHANGELOG.md").write_text("# Changelog\n\n## [9.9.9]\n", encoding="utf-8")
        self.assertOnly("changelog", self.findings())

    def test_changelog_with_the_current_version_heading_is_fine(self):
        (self.root / ALPHA / "CHANGELOG.md").write_text("# Changelog\n\n## [0.1.0] - 2026-12-15\n", encoding="utf-8")
        self.assertClean(self.findings())

    # unity-version
    def test_unity_version_must_match_ci(self):
        edit_json(self.root, ALPHA + "/package.json", lambda d: d.update({"unity": "6000.1"}))
        self.assertOnly("unity-version", self.findings())

    def test_unity_version_is_skipped_without_a_ci_file(self):
        edit_json(self.root, ALPHA + "/package.json", lambda d: d.update({"unity": "6000.1"}))
        self.assertClean(self.findings(unity_mm=None))

    # release tags
    def test_matching_tag_is_fine(self):
        (self.root / ALPHA / "CHANGELOG.md").write_text("## [0.1.0]\n", encoding="utf-8")
        (self.root / BETA / "CHANGELOG.md").write_text("## [0.1.0]\n", encoding="utf-8")
        self.assertClean(self.findings(release_tag="v0.1.0"))

    def test_tag_that_does_not_match_the_versions(self):
        found = self.findings(release_tag="v0.2.0")
        self.assertEqual({"release-tag"}, ids(found))
        self.assertTrue(all("does not match tag" in f.msg or "has no `## [0.2.0]`" in f.msg for f in found))

    def test_per_package_tag_is_rejected(self):
        found = self.findings(release_tag="com.couchcat.net@0.1.0")
        self.assertEqual({"release-tag"}, ids(found))
        self.assertIn("one tag for the whole repo", found[0].msg)

    def test_tag_needs_a_changelog_heading_for_the_version(self):
        found = self.findings(release_tag="v0.1.0")  # fixtures only have [Unreleased]
        self.assertEqual({"release-tag"}, ids(found))
        self.assertEqual(2, len(found))

    def test_release_tag_is_always_an_error_even_when_everything_else_is_warn(self):
        config = all_fail_config()
        config["levels"] = {k: "warn" for k in config["levels"]}
        found = self.findings(config, release_tag="v9.9.9")
        self.assertTrue(found and all(f.level == "fail" for f in found))


class ReleaseTagCli(RepoTest):
    def _cli(self, tag):
        return subprocess.run([sys.executable, str(SCRIPTS / "validate_packages.py"), "--root", str(self.root),
                               "--release-tag", tag], capture_output=True, text=True)

    def test_a_matching_tag_exits_0(self):
        for pkg in ("alpha", "beta"):
            (self.root / f"Packages/com.couchcat.{pkg}/CHANGELOG.md").write_text("## [0.1.0]\n", encoding="utf-8")
        self.assertEqual(0, self._cli("v0.1.0").returncode)

    def test_a_per_package_tag_exits_1_with_an_error_annotation(self):
        result = self._cli("com.couchcat.alpha@0.1.0")
        self.assertEqual(1, result.returncode)
        self.assertIn("::error", result.stdout)


if __name__ == "__main__":
    unittest.main()
