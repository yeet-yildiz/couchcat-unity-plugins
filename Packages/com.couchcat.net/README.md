# CouchCat Net

Network-agnostic interfaces for CouchCat games. Gameplay code and other plugins use these instead of Mirror, so the same code runs in couch play and online.

Status: interfaces and the local (couch play) implementation. The Mirror implementation (`com.couchcat.net.mirror`) comes next.

Design and rationale: [NETWORK-INTERFACES.md](https://github.com/yeet-yildiz/couchcat-unity-plugins/blob/main/docs/NETWORK-INTERFACES.md). The XML docs on each type are the exact contract.

## What's inside (`CouchCat.Net`)

| Area | Types | Replaces in Mirror |
| --- | --- | --- |
| Players | `PlayerId`, `IGamePlayer`, `IReadOnlyPlayerRegistry` / `IPlayerRegistry` | player object, `netId` |
| Local players | `ILocalPlayer`, `IReadOnlyLocalPlayerRegistry` / `ILocalPlayerRegistry` | `isLocalPlayer`, `NetworkClient.localPlayer` |
| Session | `IGameSession` | `isServer`, NetworkManager start/stop |
| Networked objects | `NetObjectId`, `INetObject`, `IReadOnlyNetObjectRegistry` / `INetObjectRegistry` | `NetworkIdentity`, `isOwned` |
| Client → host | `IIntent`, `IntentHandler<T>`, `IIntentSink`, `IIntentHandlers` | `[Command]` |
| Host → clients | `IMessage`, `MessageHandler<T>`, `IMessageBus` | `[ClientRpc]`, `[TargetRpc]` |
| Replicated state | `IReadOnlyNetVar<T>`, `INetVar<T>`, `IReadOnlyNetList<T>`, `INetList<T>` | `[SyncVar]`, `SyncList` |
| Spawning | `ISpawner`, `SpawnablePrefabs` | `NetworkServer.Spawn/Destroy` |
| Scenes | `ISceneFlow` | `ServerChangeScene` |
| Time | `IGameClock` | `NetworkTime.time` |
| Serialization | `INetSerializable`, `INetWriter`, `INetReader`, `NetReadException` (on core's byte codec) | Weaver readers/writers |
| Transform / animation | `IMotionSync`, `IAnimatorSync` | `NetworkTransform`, `NetworkAnimator` |

## Local implementation (`CouchCat.Net.Local`)

For couch play on one machine. Shared with the Mirror implementation: `PlayerRegistry`, `LocalPlayerRegistry`, `NetObjectRegistry`, and the `NetObject` component.

| Interface | Class | Notes |
| --- | --- | --- |
| `IGameSession` | `LocalSession` | `StartLocal` starts as authority. `Host` and `Join` fail with `Disconnected`, then `Stopped`. |
| `IIntentSink`, `IIntentHandlers`, `IMessageBus` | `LocalMessaging` | One queue in send order. Call `Dispatch()` once per frame. Queued items are dropped when the session stops. |
| `ISpawner` | `LocalSpawner` | Needs `NetObject` on the prefab root. Despawns everything when the session stops. |
| `INetObject` | `NetObject` | Put it on the root of every spawnable prefab. |
| `INetVar<T>`, `INetList<T>` | `LocalNetVar<T>`, `LocalNetList<T>` | |
| `ISceneFlow` | `LocalSceneFlow` | Single-mode async load, one at a time. |
| `IGameClock` | `LocalClock` | `Time.unscaledTimeAsDouble` |
| `IMotionSync`, `IAnimatorSync` | `LocalMotionSync`, `LocalAnimatorSync` | Components. Always have authority. |

In the Editor and development builds, `LocalMessaging` serializes and reads back every intent and message, so serialization bugs and NaN show up in couch play rather than only online.

Wiring these together, and calling `Dispatch()` each frame, is up to the game for now.

`SpawnablePrefabs` lists are checked for prefabs without a `NetObject` component when entering play mode (errors in the Console) and before every build (the build fails). Every list in the project is checked, not only the ones a build uses.

## Rules

- **Authority:** check `IGameSession.IsAuthority`, never `isServer`. Members marked "authority only" log an error and do nothing on other machines, in every implementation, including local play.
- **Local players:** check `IReadOnlyLocalPlayerRegistry.IsLocal`, never `isLocalPlayer`.
- **Read-only vs writable:** gameplay code gets the `IReadOnly...Registry` interfaces. Only implementations add and remove entries.
- **Lifetime:** a player, local player or networked object reference is valid from its Added event to its Removed event. Implementations remove themselves before they are destroyed. To keep track for longer, store the id, not the reference.
- **Throwing subscribers:** an event handler that throws is logged, and the other handlers still run. This holds for every event of the classes in this package.
- **Late subscribers:** Added/Spawned/SceneLoaded events aren't replayed. Read the current list or `CurrentScene` when you start, then listen.
- **Delivery:** intents and messages are reliable and in order. Handlers never run inside a Send call, so local play behaves like online. Messages aren't replayed to late joiners: use replicated state for that.
- **Untrusted data:** `Deserialize` on the authority reads client data. Use the bounded `ReadString(max)` / `ReadBytes(max)` and validate in the handler. Malformed data throws `NetReadException`, which drops the message and disconnects the sender.
- **No boxing:** intents and messages are (non-readonly) structs, and the generic APIs never box them. Iterate the `IReadOnlyList` properties with `for`, not `foreach`, in per-frame code.
- **Spawning:** spawn and despawn only through `ISpawner`, and refer to objects across machines by `NetObjectId`.
- **Animation:** never call `Animator.SetTrigger` on a synced object; use `IAnimatorSync`.

## Registering handlers

C# can't infer the intent or message type from a method group, so write it out. Register methods, not lambdas, so they can be removed again:

```csharp
handlers.Register<Interact>(OnInteract);      // not Register(OnInteract): CS0411
bus.Subscribe<Damaged>(OnDamaged);

void OnInteract(IGamePlayer from, in Interact intent) { ... }
void OnDamaged(in Damaged message, IGamePlayer target) { ... }   // target: null unless sent with SendTo
```

## Install

Requires **CouchCat Core**. Unity can't pull git dependencies automatically, so add both lines to your game's `Packages/manifest.json`, with `<tag>` replaced by a release tag from [Releases](https://github.com/yeet-yildiz/couchcat-unity-plugins/releases):

```json
"com.couchcat.core": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.core#<tag>",
"com.couchcat.net": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.net#<tag>"
```

Reference `CouchCat.Core` as well as `CouchCat.Net` in every asmdef whose code has an `INetSerializable` type or uses `INetWriter`, `INetReader` or `NetReadException`. Otherwise it doesn't compile (CS0012).

There is no release yet. Until the first one, use `#main`.
