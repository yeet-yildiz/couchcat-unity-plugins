# CouchCat GamePlayer

Network-agnostic player layer for CouchCat games. Gameplay code talks to `IGamePlayer`, never to a concrete player class, so the same game logic works for local couch play and networked play.

Status: scaffold only. Implementation is tracked in the repo's issues.

## Install

Add to your game's `Packages/manifest.json`:

```json
"com.couchcat.gameplayer": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.gameplayer#v0.1.0"
```
