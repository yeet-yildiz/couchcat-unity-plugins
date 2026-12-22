# CouchCat Unity Plugins

Shared Unity packages for CouchCat games: shared building blocks (`com.couchcat.core`), network-agnostic players and networking (`com.couchcat.net`), split screen, and more to come. Each plugin lives in its own folder under `Packages/` and installs on its own.

See [SYSTEMS.md](SYSTEMS.md) for the plan and design decisions.

## Installing a plugin

Add the plugin to your game's `Packages/manifest.json`, pinned to a release tag from [Releases](https://github.com/yeet-yildiz/couchcat-unity-plugins/releases) (no release yet: use `#main` until the first one):

```json
"com.couchcat.<plugin>": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.<plugin>#<tag>"
```

Unity can't pull git dependencies automatically, so also add any plugins it depends on (listed in its README).

## Contributing

- `main` is protected. Open an issue, work on a branch, open a PR. CI must pass before merging.
- To test locally, create a Unity 6000.3.23f1 project in `Sandbox/` (git-ignored) and reference the plugins with `file:` paths, e.g. `"com.couchcat.net": "file:../../Packages/com.couchcat.net"`. Running `python .github/scripts/make_ci_project.py Sandbox 6000.3.23f1` sets this up with every plugin.
- Agents and people follow the rules in [AGENTS.md](AGENTS.md). Games copy [docs/game-repo/AGENTS.md](docs/game-repo/AGENTS.md).

### Running tests locally

`scripts/run-tests.ps1` (Windows PowerShell) or `scripts/run-tests.sh` builds the CI project and runs the EditMode and PlayMode tests with the Unity version from `ci.yml`, then prints the pass/fail counts. Results and logs go to `TestResults/` (git-ignored). Options: `-Only <package>` / `--only`, `-Mode` / `--mode`, `-Filter` / `--filter`, `-UnityPath` / `--unity-path`, `-AllowEmpty` / `--allow-empty`. A run in which no test ran at all fails (usually a bad filter or a test assembly that didn't load), unless you pass `-AllowEmpty`. It only works on this repo's own CI project, not on a game. Close the Unity Editor first if it has the project open. Exit code 2 means Unity or Python was not found.

```
python3 .github/scripts/validate_packages.py
python3 -m unittest discover -s .github/scripts/tests
scripts/run-tests.ps1
```

### Adding a package

`python scripts/new_package.py new <name> --tier N [--depends net]` creates a package that already passes the checks, with placeholder EditMode and PlayMode tests to replace. See [AGENTS.md](AGENTS.md) for the tiers.

### Releases

One repo-wide tag `vX.Y.Z` for all packages. Every `package.json` version and in-repo dependency equals the tag, and each package's `CHANGELOG.md` has a `## [X.Y.Z]` heading. The release workflow checks this when a tag is pushed.
