# CouchCat SplitScreen

Splits the screen between the local players on this machine (1 to 4). Each local player gets their own camera viewport and UI, re-laid out whenever a local player is added or removed.

Built on `IReadOnlyLocalPlayerRegistry` from **CouchCat Net**, so it works the same in couch play and online, where only the players at this screen get a viewport.

Status: scaffold only. Implementation is tracked in the repo's issues.

## Install

Requires **CouchCat Net**, which requires **CouchCat Core**. Unity can't pull git dependencies automatically, so add all three lines to your game's `Packages/manifest.json`, with `<tag>` replaced by a release tag from [Releases](https://github.com/yeet-yildiz/couchcat-unity-plugins/releases):

```json
"com.couchcat.core": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.core#<tag>",
"com.couchcat.net": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.net#<tag>",
"com.couchcat.splitscreen": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.splitscreen#<tag>"
```

There is no release yet. Until the first one, use `#main`.
