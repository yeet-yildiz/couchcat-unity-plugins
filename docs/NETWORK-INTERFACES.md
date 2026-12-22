# Network-agnostic interfaces: design

Why `com.couchcat.net` looks the way it does, and what the local and Mirror implementations must do.

**Signatures and exact rules live in the code.** This doc links to each file instead of repeating signatures, so the two can't drift apart. If they disagree, the XML docs in the code win.

- **Interfaces:** `com.couchcat.net`, Mirror-free.
- **Local implementation:** same package, namespace `CouchCat.Net.Local`. Single machine, couch play. The registries and the `NetObject` component have no network code and are shared with the Mirror implementation.
- **Mirror implementation:** `com.couchcat.net.mirror`, reusable across games, the only place that references Mirror. PR after that.

---

## Mirror → ours at a glance

| Mirror | Ours | Section |
| --- | --- | --- |
| player object, `netId` | `IGamePlayer`, `PlayerId` | 1 |
| `isLocalPlayer`, `NetworkClient.localPlayer` | `ILocalPlayer`, local player registry | 2 |
| `isServer`, `isClient`, `NetworkServer.active` | `IGameSession` | 3 |
| `isOwned`, non-player `NetworkIdentity` | `INetObject` | 4 |
| `[Command]` | intents | 5 |
| `[ClientRpc]`, `[TargetRpc]` | `IMessageBus` | 6 |
| `[SyncVar]` + hook, `SyncList` | `INetVar<T>`, `INetList<T>` | 7 |
| `NetworkServer.Spawn` / `Destroy` | `ISpawner` | 8 |
| `ServerChangeScene` | `ISceneFlow` | 9 |
| `StartHost` / `StartClient` / disconnect callbacks | `IGameSession` lifecycle | 10 |
| `NetworkTime.time` | `IGameClock` | 11 |
| Weaver readers/writers | `INetSerializable` | 12 |
| `NetworkTransform`, `NetworkAnimator` | components stay; `IMotionSync`, `IAnimatorSync` | 13 |

---

## Rules that apply everywhere

- **Authority only** means: on any other machine the call logs an error and does nothing. Every implementation enforces it, including the local one, so a mistake shows up in couch play rather than first appearing online.
- **Read-only vs writable registries.** Gameplay gets `IReadOnly…Registry`. Only implementations add and remove entries, so a HUD script can't remove a player by accident.
- **Lifetime.** A reference to a player, local player or networked object is valid from its Added event to its Removed event. Implementations remove themselves *before* being destroyed. A destroyed MonoBehaviour held through an interface isn't `== null` (Unity's fake-null only works on the concrete type), so it must never be reachable. Where a reference would outlive its target, the API uses an id instead (`INetObject.OwnerId`, the spawner's `owner`).
- **Queued dispatch re-resolves players.** Intent and message handlers run later than the send, so the pipeline carries `PlayerId`s and resolves them again just before calling the handler. If the sender (intents) or target (`SendTo`) was removed in between, the intent or message is dropped. A handler therefore never receives a removed player.
- **Late subscribers.** Added, Spawned and SceneLoaded events aren't replayed. Every registry exposes its current contents, and scenes expose `CurrentScene`.
- **No boxing.** Value types implement `IEquatable<T>`. Intents and messages go through generic APIs with a struct constraint and `in` parameters. `IReadOnlyList` properties say to iterate with `for`. Tests assert zero allocations.

---

## 1. Players: [`IGamePlayer`](../Packages/com.couchcat.net/Runtime/Players/IGamePlayer.cs), [`PlayerId`](../Packages/com.couchcat.net/Runtime/Players/PlayerId.cs), [registries](../Packages/com.couchcat.net/Runtime/Players/IPlayerRegistry.cs)

A player's identity and state, with no local or network concepts. Exists on every machine.

| | Local | Mirror |
| --- | --- | --- |
| `Id` | counter starting at 1 | assigned by the server, identical everywhere (SyncVar set in `OnStartServer`, or derived from `netId`) |
| `DisplayName` / `Changed` | field + event | SyncVar with a hook that raises `Changed` |
| `TryAdd` | `OnEnable` | `OnStartClient` (every machine adds every player) |
| `Remove` | `OnDisable` | `OnStopClient` |

**The registry never assigns ids.** If each machine numbered players itself, the numbers wouldn't match online.

## 2. Local players: [`ILocalPlayer`](../Packages/com.couchcat.net/Runtime/LocalPlayers/ILocalPlayer.cs), [registries](../Packages/com.couchcat.net/Runtime/LocalPlayers/ILocalPlayerRegistry.cs)

The local player's GameObject, which Mirror calls `isLocalPlayer`, but up to 4 per machine. Each one has a **local player index**, Unity's term (`PlayerInput.playerIndex`). It isn't called a "seat", because that means a table seat in bjm.

"Local" isn't a flag on `IGamePlayer`: it's a property of the machine. With 2 players on PC A and 1 on PC B, there are 3 `IGamePlayer`s everywhere, but different local players on each PC.

| | Local | Mirror |
| --- | --- | --- |
| add | `LocalPlayer` component, on enable | `OnStartLocalPlayer` (first couch player), `OnStartAuthority` (extra couch players; Mirror allows one local player per connection) |
| remove | on disable | `OnStopLocalPlayer` / `OnStopAuthority` / `OnStopClient` |

**Order:** the player is added before its local player, and the local player is removed before its player. A registered local player's `Player` is therefore always registered too.

How `isLocalPlayer` checks are replaced:
- **"Is this player mine?"** Use `IsLocal` or `TryGetLocalPlayer`.
- **"Only run for me"** (camera, input, look raycasts). Put those components on the player, disabled, and enable them on `LocalPlayerAdded`. Then no script checks a flag in `Update`.
- **"Find the local player."** Use `LocalPlayers`, or hand per-player UI its own local player when it's created.

## 3. Authority: [`IGameSession`](../Packages/com.couchcat.net/Runtime/Session/IGameSession.cs)

| | Local | Mirror |
| --- | --- | --- |
| `IsAuthority` | `true` while active | `NetworkServer.active` |
| `IsNetworked` | `false` | `true` while active |

Gameplay checks `IsAuthority`, never `isServer`.

## 4. Networked objects: [`INetObject`, registries](../Packages/com.couchcat.net/Runtime/Objects/INetObject.cs), [`NetObjectId`](../Packages/com.couchcat.net/Runtime/Objects/NetObjectId.cs)

Doors, items and pickups: networked, but not players. Intents and messages refer to them by `NetObjectId`, never GameObject.

| | Local | Mirror |
| --- | --- | --- |
| `Id` | counter starting at 1 | `netId` |
| `OwnerId` | field | the player played through `connectionToClient` |
| `IsOwnedLocally` | owner is a local player | `isOwned` |

## 5. Client → host: [intents](../Packages/com.couchcat.net/Runtime/Messaging/Intents.cs) (replace `[Command]`)

Game logic lives in one handler per intent type, which runs on the authority. Both paths (local and Mirror) run that same handler.

**Sender validation.** One connection can carry up to 4 local players, so the sender can't be derived from the connection. Instead:
1. The client sends the sending player's `PlayerId` along with the intent.
2. The authority checks that the id belongs to a player played through that connection.
3. If it doesn't, the intent is dropped and logged.
4. Just before the handler runs, the id is resolved again. If the player was removed in the meantime, the intent is dropped.

| | Local | Mirror |
| --- | --- | --- |
| `Send` | queued; the handler runs later, never inside `Send` | serialize, send a `NetworkMessage` with the `PlayerId` to the server, validate, then dispatch |

Running handlers later even in local play is deliberate (it was open question 2). Code that only works because the handler ran synchronously would break online, so that bug shows up in couch play first.

## 6. Host → clients: [`IMessageBus`](../Packages/com.couchcat.net/Runtime/Messaging/Messages.cs) (replaces `[ClientRpc]` / `[TargetRpc]`)

Real `[ClientRpc]`/`[Command]` methods only work inside a Mirror `NetworkBehaviour`, so they can't appear in a Mirror-free interface. Mirror's `NetworkMessage` system can carry generic payloads from one place in the adapter, so we use that instead.

- **`SendTo(target, …)`** passes `target` to the handler. When several local players share a machine, each handler can tell who the message is for. Broadcasts pass `null`.
- **Delivery:** reliable and in order. Handlers never run inside a Send call. Messages aren't replayed to late joiners: anything they need must be replicated state.
- **Targets are re-resolved:** if a `SendTo` target is no longer a local player when the handler would run, the message is dropped.
- **Ordering with spawning:** a message sent after `Spawn` arrives after `Spawned` on every machine, so its `NetObjectId`s resolve.

| | Local | Mirror |
| --- | --- | --- |
| `SendToAll` | queue for subscribers | `NetworkServer.SendToAll` with a wrapper message |
| `SendTo` | queue for subscribers, with target | `conn.Send` to the target's connection, with the target's `PlayerId` |
| host receives its own messages | yes | yes (the host is also a client) |

## 7. Replicated state: [`INetVar<T>`, `INetList<T>`](../Packages/com.couchcat.net/Runtime/State/NetVars.cs) (replace `[SyncVar]` / `SyncList`)

Late joiners get current values without change events, so read the value when you start.

The Mirror implementation has two options (open question 1):
- **(a) Real `[SyncVar]`s per adapter class,** exposed as `IReadOnlyNetVar<T>`. Simple and uses Mirror's tested code, but every replicated field needs Mirror code.
- **(b) A generic net-var over the message bus.** Fully reusable, but it reinvents SyncVar, including late-join state.

The interface is the same for both, so this can be decided in the Mirror PR.

## 8. Spawning: [`ISpawner`](../Packages/com.couchcat.net/Runtime/Spawning/ISpawner.cs), [`SpawnablePrefabs`](../Packages/com.couchcat.net/Runtime/Spawning/SpawnablePrefabs.cs)

Mirror does the replication: `NetworkServer.Spawn` creates the object on every client, including late joiners. Our job is to make it impossible to bypass, and to make setup mistakes fail loudly:

| How it breaks | Guard |
| --- | --- |
| A client spawns something, so it exists only there | Authority only. Clients send an intent and the host spawns. |
| The prefab isn't registered, so clients can't create it | One shared `SpawnablePrefabs` asset, registered with Mirror on every machine at startup. `Spawn` rejects unlisted prefabs. Empty and duplicate entries are ignored and reported in the Inspector. |
| The prefab has no `NetworkIdentity` | An editor check on the list, plus a runtime error when spawning with Mirror. |
| The host sets values after spawning, so clients get defaults | The `setup` callback runs before the network spawn, so replicated values go out with it. |
| `Object.Destroy` on a networked object leaves ghosts | Always `Despawn`. The Mirror implementation logs an error otherwise. |
| A GameObject reference is sent to another machine | Every spawned object is an `INetObject`. Refer to it by `NetObjectId`. |
| The prefab has no `NetObject` component | Reported in the Inspector when it's added to `SpawnablePrefabs`, as an error when entering play mode, and it fails the build. `Spawn` also returns null and logs an error. |

The local spawner enforces the same rules. Spawners assign ids and owners through the `NetObject` component, so a prefab's root needs `NetObject` specifically, not just any `INetObject`, and the prefab check enforces that. Its binding methods are internal; `CouchCat.Net.Mirror` gets them through `InternalsVisibleTo`. The `setup` callback runs before the id is assigned, as with Mirror. Test plan for the Mirror PR: run a host and a client in one process, spawn on the host, and assert the object appears on the client with its `setup` values.

## 9. Scenes: [`ISceneFlow`](../Packages/com.couchcat.net/Runtime/Scenes/ISceneFlow.cs)

- **Local:** `SceneManager.LoadSceneAsync`.
- **Mirror:** `NetworkManager.ServerChangeScene`, plus the client scene callbacks.

## 10. Session lifecycle: [`IGameSession`](../Packages/com.couchcat.net/Runtime/Session/IGameSession.cs)

Every start ends in exactly one of:
- `Started` (success)
- `Disconnected(reason)` followed by `Stopped` (failure, including a failed `Join`)
- `Stopped` alone (cancelled with `Leave()`)

A "Connecting…" UI closes on `Started` or `Stopped` and can't hang. Connections are never exposed: peers appear as players. The transport (KCP, Steam) is chosen per game inside the Mirror implementation.

## 11. Time: [`IGameClock`](../Packages/com.couchcat.net/Runtime/Clock/IGameClock.cs)

`Now` is synchronised within latency, but has an **arbitrary starting point**: only differences between two values mean anything. The pattern is that the authority stores an end time in replicated state, and every machine compares against it.

- **Real time:** it ignores `Time.timeScale`. If it followed `timeScale`, pausing couch play would freeze timers that keep running online.
- **Never goes backwards** on one machine. A client's estimate of the host clock can be corrected downwards, so the Mirror implementation holds the last value until the estimate catches up.

- **Local:** `Time.unscaledTimeAsDouble`.
- **Mirror:** `NetworkTime.time`, clamped so it never decreases. To check in the Mirror PR: that Mirror's clock is unscaled too.

## 12. Serialization: [`INetSerializable`](../Packages/com.couchcat.net/Runtime/Serialization/INetSerializable.cs)

Mirror's code generator only covers assemblies that reference Mirror. Our intents and messages live in Mirror-free assemblies, so they serialize themselves.

The reading and writing itself is [core's byte codec](../Packages/com.couchcat.core/README.md#bytes), shared with saves. `INetWriter` and `INetReader` extend `IByteWriter` and `IByteReader` with the ids that only net knows, and `NetReadException` is a `ByteReadException`.

- **One named method per type** (`WriteInt`, …), not overloads, so a write and its read can't silently disagree. Enums go through their underlying type; lists are a count followed by the items.
- **Untrusted input.** On the authority, `Deserialize` reads client data.
  - Strings and bytes only have bounded reads (`ReadString(max)`, `ReadBytes(max)`).
  - `ReadString(max)` counts characters (`string.Length`). The encoded size is checked before allocating.
  - Any truncated, oversized or malformed data throws `NetReadException`. Malformed includes NaN and infinity in float, vector and quaternion reads, so a client can't inject them into positions or physics.
  - The pipeline drops the message. On the authority, it also disconnects the client. On a client, a message from the authority that fails to read is logged as an error (a bug or version mismatch), and the client stays connected.
- **Writers refuse non-finite values.** The Send call logs an error naming the type and sends nothing, so a NaN bug on the host shows up on the host instead of as silent drops on every client. To send "unbounded", use a flag or sentinel.
- **Mirror:** `INetWriter`/`INetReader` wrap `NetworkWriter`/`NetworkReader`. One wrapper message carries a stable type id and the payload. The type id is a hash of the full type name, checked for collisions at startup.
- **Local:** in the Editor and development builds, every intent and message is serialized and read back when it is sent, and handlers receive the copy. This catches a non-finite value or a `Deserialize` that doesn't match its `Serialize` (including one that leaves bytes unread) in couch play, not only online: the Send call logs an error and sends nothing. The same goes for a string that isn't valid UTF-16 (a lone surrogate from cutting an emoji in half) and for any other exception thrown by `Serialize` or `Deserialize`. Release builds pass the struct directly. (Raised in review on the interfaces PR.)
- Intents and messages can't be `readonly struct`, because `Deserialize` writes into them.

## 13. Transform and animation: [`IMotionSync`](../Packages/com.couchcat.net/Runtime/Sync/IMotionSync.cs), [`IAnimatorSync`](../Packages/com.couchcat.net/Runtime/Sync/IAnimatorSync.cs)

The Mirror components (`NetworkTransform`, `NetworkAnimator`) stay on the prefabs and do the syncing. Gameplay keeps setting `transform.position` and animator floats/bools/ints as usual. Two things leak into gameplay code, so each gets a wrapper that does the local-or-Mirror check once:

1. **Triggers aren't synced** by `animator.SetTrigger`. Mirror needs `networkAnimator.SetTrigger`.
2. **Authority and teleporting.** Only the side with authority may move or animate the object. Teleports must go through Mirror, or remote copies slide across the map.

| | Local | Mirror |
| --- | --- | --- |
| triggers | `animator.SetTrigger` | `networkAnimator.SetTrigger` |
| `HasMovementAuthority` / `HasAnimatorAuthority` | `true` | from the component's sync direction: owner, or server |
| `Teleport` | set position and rotation; a `CharacterController` is disabled around the move, a 3D `Rigidbody` is moved directly | Mirror's teleport/reset API |

To verify in the Sandbox during the Mirror PR: the components sit idle when no network is running, so one prefab works in couch play too.

**Not abstracted:** client prediction and lag compensation, interest management, the transport, and per-prefab sync settings.

---

## Open questions

1. **Replicated state (section 7):** real SyncVars per adapter (a), or a generic net-var over messages (b)? Decide in the Mirror PR; the interface doesn't change.
2. ~~**Local intent timing**~~ **Decided:** queued, never inside `Send`, so local play behaves like online.
3. **Serialization (section 12):** keep hand-written `Serialize`/`Deserialize`, or later add a source generator that writes them? The interface stays the same either way.
4. **Host as player:** the host receives its own `SendToAll`. Every message handler must be safe to run on the host.
5. **Authority validation:** sender validation is decided (section 5). Still open: should the intent pipeline offer a standard "may this player do this?" hook (range checks, ownership), or does each handler check?
6. ~~**Package split**~~ **Decided:** interfaces and the local implementation in `com.couchcat.net`, Mirror in `com.couchcat.net.mirror`. The `gameplayer` package is removed.

## Order

| PR | Contents |
| --- | --- |
| 1: interfaces | all sections (this PR) |
| 2: local implementation | every interface, single machine; registries and the queued intent/message bus first |
| then | wiring: one setup object or games constructing each piece, and what calls `LocalMessaging.Dispatch` each frame |
| 3: Mirror implementation | `com.couchcat.net.mirror`; settles open question 1; host+client tests |
| then | split screen on the local player registry; input; interaction |
