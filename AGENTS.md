# AGENTS.md: rules for working in this repo

Shared Unity packages for CouchCat games (`Packages/`). Read [SYSTEMS.md](SYSTEMS.md) for the plan and [docs/NETWORK-INTERFACES.md](docs/NETWORK-INTERFACES.md) for the net design before you change anything.

How to read this file: **P#, R#, D#** are the pitfalls, rules and decisions defined in [issue #10](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10). *Checked by* names the check in [.github/couchcat-checks.json](.github/couchcat-checks.json) that enforces a rule. A rule marked **planned** describes a type that does not exist yet; follow the intent now and use the type once its issue lands.

## Workflow

- **W1.** One issue, one branch, one PR. `main` is protected and CI must pass. Name the branch `<prefix>/<a-few-words>`, for example `ci/r4-global-qualified-names`, never just an issue number. Prefixes: `feature/` new functionality, `fix/` a bug fix, `ci/` checks, workflows and scripts, `docs/` docs only, `refactor/` no change in behaviour, `test/` tests only, `chore/` upkeep (dependencies, config, versions). Source: [README, Contributing](README.md#contributing), [issue #32](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/32).
- **W2.** Keep a PR to about 400 runtime lines, and at most 600 runtime + docs lines added. Tests are not capped but are reported. Source: [issue #10](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10), P15. *Checked by* `pr-size` (warns).
- **W3.** Before you push, run all three and paste the test summary into the PR. Source: [P7](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10).
  - `python3 .github/scripts/validate_packages.py`
  - `python3 -m unittest discover -s .github/scripts/tests`
  - `scripts/run-tests.ps1` (Windows) or `scripts/run-tests.sh`, which run EditMode and PlayMode
- **W4.** Change the docs in the same PR: the package README, [SYSTEMS.md](SYSTEMS.md), `docs/`. Source: P9. *Checked by* `doc-links`.
- **W5.** Releases use one repo-wide tag `vX.Y.Z`. Every package `version` and every in-repo dependency version equals it. Add a `## [Unreleased]` CHANGELOG entry for each changed package, and tick "breaking change" in the PR template when public API, package names, tiers or assembly names change. Source: [README, Contributing](README.md#contributing). *Checked by* `lockstep`, `changelog`, and the release workflow.
- **W6.** Check levels live in [.github/couchcat-checks.json](.github/couchcat-checks.json). Flip a check to `fail` only when `main` is clean for it. Source: [issue #10](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10).

## Review

- **V1.** Draft every issue and PR (title, body and label) in chat and wait for the user to approve it before creating it on GitHub. Feedback on a draft isn't approval: revise the draft and show it again. Source: [issue #32](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/32).
- **V2.** Create it with the label that matches its type: `bug` for a fix, `enhancement` for a new feature or check, `documentation` for docs only. Source: [issue #32](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/32).

## Package graph

Tiers are declared in each `package.json` as `"couchcat": {"tier": N}`.

| Tier | Packages |
| --- | --- |
| 0 | `core` |
| 1 | `net`, content ([#15](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/15)), platform ([#21](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/21)), save ([#23](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/23)) |
| 2 | flow ([#16](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/16)), input ([#17](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/17)), `save.net` ([#23](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/23)), `net.prediction` ([#26](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/26)) |
| 3 | `splitscreen`, interaction ([#19](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/19)) |
| provider | `net.mirror` ([#20](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/20)), `platform.steam` ([#21](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/21)) |

- **G1.** Depend only on strictly lower tiers, and never on a provider. Source: [R2](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10). *Checked by* `R2-tiers`.
- **G2.** No cycles between packages or assemblies. Source: [R1](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10). *Checked by* `R1-cycles`.
- **G3.** Assembly references equal the `package.json` dependencies. Tests reference only their own package and declared ones. Every `.cs` file is under an asmdef, and every `.meta` has a GUID that no other `.meta` in the repo has. Source: [R3](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10). *Checked by* `R3-asmdef-deps`.
- **G4.** Mirror only in `com.couchcat.net.mirror`, Facepunch only in `*.steam` packages. A type of your own named `Mirror` or `Steamworks` is fine: the check skips `Mirror.X` where C# finds your type first: inside the namespace or type that declares it, under a `using` of its namespace written inside a `namespace` block, or under an alias (`using Mirror = CouchCat.Ui.Mirror;`). A `using` of a namespace at the top of the file counts for `Mirror` only, because a visible Facepunch wins over it. `global::Mirror.X` is yours only if you declare the type outside any namespace. A namespace such as `CouchCat.Mirror` counts too, but never declare `Mirror` or `Steamworks` as a top-level namespace: that adds to the real one. If the check reports one that is yours, write more of its name: `Ui.Mirror.X` for a type, `this.Mirror.X` for a member. A type outside any namespace has no longer name, so move it into one. Source: R4, [SYSTEMS.md, Mirror dependency](SYSTEMS.md#mirror-dependency). *Checked by* `R4-third-party`.
- **G4a.** Unity's asmdef inspector writes references as `GUID:...`. A GUID that is not one of this repo's assemblies is refused (it could be Mirror or Facepunch). Prefer referencing by name. If you need a Unity assembly by GUID, find its GUID in the `.asmdef.meta` next to the package's asmdef, and add `"<guid>": "<assembly name>"` to `allowedGuids` in [couchcat-checks.json](.github/couchcat-checks.json). Today it lists the TestRunner, TextMeshPro, UI and Input System assemblies. Source: R4. *Checked by* `R4-third-party`.
- **G5.** Every package compiles with only its own dependencies. Source: R5. *Checked by* the `compile-alone` job in [ci.yml](.github/workflows/ci.yml).
- **G6.** Create packages with `python scripts/new_package.py new <name> --tier N`. Git-installed packages are read-only, so every file needs a committed `.meta` with a unique GUID. Source: [SYSTEMS.md, Repo layout](SYSTEMS.md#repo-layout).
- **G7.** `InternalsVisibleTo` only names the package's own `Tests/` or `Editor/` assemblies. Anything else goes in `"couchcat": {"internalsVisibleTo": [...]}` with the reason in the PR. Prefer public API. Source: [P5](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10). *Checked by* `internals-visible-to`.

## Code

- **C1.** One throwing subscriber must not stop the others. Raise events through core's `SafeEvent<T>`. Net still uses its own internal `SafeEvents` until [#14](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/14). A bare `?.Invoke(` in `Runtime/` needs `// unguarded: <reason>`. Source: P1. *Checked by* `unguarded-invoke` (warns).
- **C2.** Change state first, raise events last, and never make cleanup depend on subscriber order. Put a session's cleanup in core's `Teardown`. Net's `LocalSession` still uses its own events until [#14](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/14). Source: P2, [core README](Packages/com.couchcat.core/README.md#teardown), [net README, Rules](Packages/com.couchcat.net/README.md#rules).
- **C3.** Handlers never run inside `Send`, and re-entrant entry points are guarded with core's `ReentrancyGuard`. Net's `Dispatch` still uses its own flag until [#14](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/14). Source: P3, [net README, Rules](Packages/com.couchcat.net/README.md#rules).
- **C4.** Editor and development builds may add checks, never different behaviour. Source: [P4](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10).
- **C5.** An editor check and the runtime share one predicate, for example `SpawnablePrefabs.FindProblems`. Source: [P6](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10).
- **C6.** No `Find*` lookups or singletons in `Runtime/`. Pass dependencies in; the composition root is **planned** ([#14](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/14)). A justified exception carries `// find: <reason>`. Source: P10. *Checked by* `find`.
- **C7.** Authority logic reads time from `IGameClock` and randomness from `NetRandom` (**planned**, [#16](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/16)). Packages marked `"deterministic": true` use no `UnityEngine.Random`, `System.Random`, `Time.time` and friends, `DateTime.Now` or `StartCoroutine`. Net allows them only on a `// time-source: <reason>` line. Source: P13. *Checked by* `determinism`.
- **C8.** Phases are data, not coroutines, so they can be serialized. Data-only state machines are **planned** ([#16](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/16)). Source: P11.
- **C9.** Identify content by key, never by an enum value on the wire. Core has `ContentKey`; definitions and catalogs are **planned** ([#15](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/15)). Source: P14, [core README](Packages/com.couchcat.core/README.md#content-keys).
- **C10.** In net code use `IGameSession.IsAuthority` and `IReadOnlyLocalPlayerRegistry.IsLocal`, store ids rather than references, and spawn only through `ISpawner`. Source: [net README, Rules](Packages/com.couchcat.net/README.md#rules).
- **C11.** Per-frame code allocates nothing: no boxing, and `for` over `IReadOnlyList`. Allocation assertions are **planned** ([#12](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/12)). Source: P8.
- **C12.** Gate input in one place, through the input package (**planned**, [#17](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/17)). Source: P12.
- **C13.** Never use `?.` or `??` on a `UnityEngine.Object` that may have been destroyed; compare with `!= null`. Source: [Unity's null check for destroyed objects](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Object-operator_eq.html).

## Tests

- **T1.** A package with `Runtime/` code has an EditMode assembly and a PlayMode assembly. Logic goes in EditMode; frames, scenes and object lifetime go in PlayMode. Replace the generated placeholder tests. Source: [P7](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10). *Checked by* `playmode-tests`.
- **T2.** A new check gets a fixture test in `.github/scripts/tests`. Source: [issue #10](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10).

## Commands

```
python3 .github/scripts/validate_packages.py
python3 -m unittest discover -s .github/scripts/tests
scripts/run-tests.ps1 -Only com.couchcat.net -Mode EditMode   # fails if no test ran
python scripts/new_package.py new <name> --tier 2 --depends net
python scripts/new_package.py add-playmode <package>
```
