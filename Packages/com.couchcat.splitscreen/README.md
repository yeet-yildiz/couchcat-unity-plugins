# CouchCat SplitScreen

Splits the screen between local `IGamePlayer`s (1 to 4). Each player gets their own camera viewport and UI, re-laid out whenever a player joins or leaves.

Status: scaffold only. Implementation is tracked in the repo's issues.

## Install

Requires **CouchCat GamePlayer**. Unity can't pull git dependencies automatically, so add both lines to your game's `Packages/manifest.json`:

```json
"com.couchcat.gameplayer": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.gameplayer#v0.1.0",
"com.couchcat.splitscreen": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.splitscreen#v0.1.0"
```
