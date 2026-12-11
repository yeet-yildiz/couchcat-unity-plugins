# CouchCat Net

Network-agnostic interfaces for CouchCat games. Gameplay code and other plugins use these instead of Mirror, so the same code runs in couch play and online.

Status: interfaces only. The local implementation and the Mirror implementation (`com.couchcat.net.mirror`) come next.

Design and rationale: [`docs/NETWORK-INTERFACES.md`](../../docs/NETWORK-INTERFACES.md).

## What's inside (`CouchCat.Net`)

| Area | Types | Replaces in Mirror |
| --- | --- | --- |
| Players | `PlayerId`, `IGamePlayer`, `IPlayerRegistry` | player object, `netId` |
| Local players | `ILocalPlayer`, `ILocalPlayerRegistry` | `isLocalPlayer`, `NetworkClient.localPlayer` |
| Session | `IGameSession` | `isServer`, NetworkManager start/stop |
| Networked objects | `NetObjectId`, `INetObject`, `INetObjectRegistry` | `NetworkIdentity`, `isOwned` |
| Client → host | `IIntent`, `IIntentSink`, `IIntentHandlers` | `[Command]` |
| Host → clients | `IMessage`, `IMessageBus` | `[ClientRpc]`, `[TargetRpc]` |
| Replicated state | `IReadOnlyNetVar<T>`, `INetVar<T>`, `IReadOnlyNetList<T>`, `INetList<T>` | `[SyncVar]`, `SyncList` |
| Spawning | `ISpawner`, `SpawnablePrefabs` | `NetworkServer.Spawn/Destroy` |
| Scenes | `ISceneFlow` | `ServerChangeScene` |
| Time | `IGameClock` | `NetworkTime.time` |
| Serialization | `INetSerializable`, `INetWriter`, `INetReader` | Weaver readers/writers |
| Transform / animation | `IMotionSync`, `IAnimatorSync` | `NetworkTransform`, `NetworkAnimator` leaks |

## Rules

- Check `IGameSession.IsAuthority`, never `isServer`. Check `ILocalPlayerRegistry.IsLocal`, never `isLocalPlayer`.
- Intents and messages are structs. The generic APIs never box them.
- Iterate the `IReadOnlyList` properties with `for`, not `foreach`, in per-frame code.
- Spawn and despawn only through `ISpawner`, and refer to objects across machines by `NetObjectId`.
- Never call `Animator.SetTrigger` on a synced object; use `IAnimatorSync`.

## Install

```json
"com.couchcat.net": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.net#v0.1.0"
```
