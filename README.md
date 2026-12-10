# CouchCat Unity Plugins

Shared Unity packages for CouchCat games: players, split screen, and more to come. Each plugin lives in its own folder under `Packages/` and installs on its own.

See [SYSTEMS.md](SYSTEMS.md) for the plan and design decisions.

## Installing a plugin

Add the plugin to your game's `Packages/manifest.json`, pinned to a release tag:

```json
"com.couchcat.<plugin>": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.<plugin>#v0.1.0"
```

Unity can't pull git dependencies automatically, so also add any plugins it depends on (listed in its README).

## Contributing

- `main` is protected. Open an issue, work on a branch, open a PR. CI must pass before merging.
- To test locally, create a Unity 6000.1.17f1 project in `Sandbox/` (git-ignored) and reference the plugins with `file:` paths, e.g. `"com.couchcat.gameplayer": "file:../../Packages/com.couchcat.gameplayer"`.
