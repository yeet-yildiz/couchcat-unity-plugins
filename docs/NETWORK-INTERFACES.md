# Network-agnostic interfaces: everything we need

Covers everything gameplay code needs from "the network", so it never touches Mirror directly.

**Source of truth:** the code in `Packages/com.couchcat.net`. The signatures below are summaries; XML docs in the code carry the exact rules.

- **Interfaces:** live in the Mirror-free package `com.couchcat.net`.
- **Local implementation:** in the same package. It is the single-machine, couch-play version.
- **Mirror implementation:** in `com.couchcat.net.mirror`. It is reusable across games and is the only place that references Mirror.

Each section lists the Mirror concept it replaces, the proposed interface, what each implementation does, and when we need it.

---

## Mirror → ours at a glance

| Mirror | Ours | Section |
| --- | --- | --- |
| player object, `netId` | `IGamePlayer`, `PlayerId` | 1 |
| `isLocalPlayer`, `NetworkClient.localPlayer` | `ILocalPlayer`, `ILocalPlayerRegistry` | 2 |
| `isServer`, `isClient`, `NetworkServer.active` | `IGameSession` | 3 |
| `isOwned`, authority, non-player `NetworkIdentity` | `INetObject` | 4 |
| `[Command]` | `IIntentSink` (client → host) | 5 |
| `[ClientRpc]`, `[TargetRpc]` | `IMessageBus` (host → clients) | 6 |
| `[SyncVar]` + hook, `SyncList` | `INetVar<T>`, `Changed` events | 7 |
| `NetworkServer.Spawn` / `Destroy` | `ISpawner` | 8 |
| `ServerChangeScene` | `ISceneFlow` | 9 |
| `StartHost` / `StartClient` / connect and disconnect callbacks | `IGameSession` lifecycle | 10 |
| `NetworkTime.time` | `IGameClock` | 11 |
| Weaver readers/writers | `INetSerializable` | 12 |
| `NetworkTransform`, `NetworkAnimator` | components stay; `IMotionSync`, `IAnimatorSync` cover triggers, authority and teleport | 13 |

---

## 1. Players: `IGamePlayer`, `IPlayerRegistry` (now, GamePlayer issue)

```csharp
public readonly struct PlayerId : IEquatable<PlayerId> { public int Value { get; } }

public interface IGamePlayer
{
    PlayerId Id { get; }
    string DisplayName { get; }
    event Action<IGamePlayer> Changed;   // any replicated field changed (name, team...)
}

public interface IPlayerRegistry
{
    IReadOnlyList<IGamePlayer> Players { get; }   // iterate with for, not foreach
    event Action<IGamePlayer> PlayerAdded;
    event Action<IGamePlayer> PlayerRemoved;
    bool TryGet(PlayerId id, out IGamePlayer player);
    bool TryAdd(IGamePlayer player);      // called by the implementation; false on None or duplicate id
    bool Remove(IGamePlayer player);
}
```

| | Local | Mirror |
| --- | --- | --- |
| `Id` | counter | assigned by the server, kept identical on all machines (a SyncVar set in `OnStartServer`, or derived from `netId`) |
| `DisplayName` / `Changed` | field + event | SyncVar with a hook that raises `Changed` |
| `TryAdd` | `OnEnable` | `OnStartClient` (every machine adds every player) |
| `Remove` | `OnDisable` | `OnStopClient` |

**Rule:** the registry never generates ids. It only rejects duplicates. If each machine numbered players itself, the numbers wouldn't match online.

---

## 2. Local players: `ILocalPlayer`, `ILocalPlayerRegistry` (now, GamePlayer issue)

**Naming:** each local player gets a **local player index** (0–3), the same term Unity uses (`PlayerInput.playerIndex`, `splitScreenIndex`). We avoid "seat", because in bjm a seat is a chair at the table.

The local player's GameObject: what Mirror calls `isLocalPlayer`, but up to 4 per machine.

```csharp
public interface ILocalPlayer
{
    GameObject GameObject { get; }
    Camera Camera { get; }
    Canvas Hud { get; }                    // optional
    IGamePlayer Player { get; }
    event Action<ILocalPlayer> ViewChanged;  // camera or HUD swapped (respawn, spectate)
}

public interface ILocalPlayerRegistry
{
    int MaxLocalPlayers { get; }           // 4
    IReadOnlyList<ILocalPlayer> LocalPlayers { get; }   // iterate with for, not foreach
    event Action<ILocalPlayer, int> LocalPlayerAdded;   // (player, local index)
    event Action<ILocalPlayer, int> LocalPlayerRemoved;
    bool TryAdd(ILocalPlayer player, out int localIndex);  // lowest free index; false when full
    void Remove(ILocalPlayer player);
    bool TryGetLocalIndex(ILocalPlayer player, out int localIndex);
    bool TryGetLocalPlayer(IGamePlayer player, out ILocalPlayer local);
    bool IsLocal(IGamePlayer player);
}
```

| | Local | Mirror |
| --- | --- | --- |
| add | `LocalPlayer` component, on enable | `OnStartLocalPlayer` (first couch player), `OnStartAuthority` (extra couch players) |
| remove | on disable | `OnStopLocalPlayer` / `OnStopAuthority` / `OnStopClient` |

Replaces `isLocalPlayer`:
- "Is this player mine?" becomes `IsLocal` / `TryGetLocalPlayer`.
- "Only run for me" becomes components enabled on `LocalPlayerAdded`.
- "Find the local player" becomes `LocalPlayers`.

---

## 3. Session and authority: `IGameSession` (with Interaction)

"Am I the one who decides?" without asking Mirror.

```csharp
public interface IGameSession
{
    bool IsAuthority { get; }    // runs game rules (host / server)
    bool IsNetworked { get; }    // false in pure couch play
    bool IsActive { get; }       // a game session is running
}
```

| | Local | Mirror |
| --- | --- | --- |
| `IsAuthority` | `true` | `NetworkServer.active` |
| `IsNetworked` | `false` | `true` |

**Rule:** gameplay checks `IsAuthority`, never `isServer`.

---

## 4. Non-player networked objects: `INetObject` (with Interaction)

Doors, items and pickups are networked but aren't players.

```csharp
public readonly struct NetObjectId : IEquatable<NetObjectId> { public uint Value { get; } }

public interface INetObject
{
    NetObjectId Id { get; }          // same on all machines
    GameObject GameObject { get; }
    IGamePlayer Owner { get; }       // null = owned by the authority
    bool IsOwnedLocally { get; }     // Mirror isOwned
    event Action<INetObject> OwnerChanged;
}

public interface INetObjectRegistry
{
    bool TryGet(NetObjectId id, out INetObject obj);
}
```

| | Local | Mirror |
| --- | --- | --- |
| `Id` | counter | `netId` |
| `Owner` | field | `connectionToClient` mapped to the player |
| `IsOwnedLocally` | owner is a local player here | `isOwned` |

Needed so that intents and messages can refer to objects ("interact with door #12") without Mirror types.

---

## 5. Client → host requests: `IIntentSink` (replaces `[Command]`) (with Interaction)

```csharp
public interface IIntent { }   // marker; intents are structs

public interface IIntentSink
{
    void Send<T>(IGamePlayer from, in T intent) where T : struct, IIntent, INetSerializable;
}

public delegate void IntentHandler<T>(IGamePlayer from, in T intent) where T : struct, IIntent, INetSerializable;

public interface IIntentHandlers   // authority side; exactly one handler per intent type
{
    void Register<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable;   // throws if one exists
    bool Unregister<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable;
}
```

| | Local | Mirror |
| --- | --- | --- |
| `Send` | calls the handler directly (or queues it, see open questions) | serialize, then a `NetworkMessage` to the server, then dispatch to the handler |
| sender | given | **the server overrides `from` with the connection's player**, so clients can't impersonate |

Generic `Send<T>` with a struct constraint means intents are never boxed.

**Rule:** game logic lives in the handler and exists once. Both paths run it.

---

## 6. Host → clients calls: `IMessageBus` (replaces `[ClientRpc]` / `[TargetRpc]`) (with Interaction)

Effects, sounds and UI events that the host tells clients about.

```csharp
public interface IMessage { }

public interface IMessageBus
{
    // authority side
    void SendToAll<T>(in T msg) where T : struct, IMessage, INetSerializable;
    void SendTo<T>(IGamePlayer target, in T msg) where T : struct, IMessage, INetSerializable;   // TargetRpc
    void SendToAllExcept<T>(IGamePlayer except, in T msg) where T : struct, IMessage, INetSerializable;

    // every machine
    void Subscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable;   // MessageHandler<T>(in T message)
    bool Unsubscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable;
}
```

| | Local | Mirror |
| --- | --- | --- |
| `SendToAll` | invoke subscribers | `NetworkServer.SendToAll` with a wrapper message |
| `SendTo` | invoke subscribers (everyone is on this machine) | `conn.Send` to that player's connection |
| host also receives? | yes | yes: the host is a client too |

**Why messages and not real RPCs:** `[ClientRpc]` and `[Command]` only work inside a `NetworkBehaviour` with Mirror's code generation, so they can't appear in a Mirror-free interface. Mirror's `NetworkMessage` system can carry generic payloads from one place in the adapter.

**Several local players on one target machine:** `SendTo(player)` reaches the machine. Subscribers check `TryGetLocalPlayer` to find which local player the message is for.

---

## 7. Replicated state: `INetVar<T>` (replaces `[SyncVar]`) (later; players use `Changed` for now)

```csharp
public interface IReadOnlyNetVar<T>
{
    T Value { get; }
    event Action<T, T> Changed;   // (old, new)
}

public interface INetVar<T> : IReadOnlyNetVar<T>
{
    void Set(T value);            // authority only; ignored or throws on clients
}
```

- **Local:** a field and an event.
- **Mirror:** two options.
  - (a) Each adapter class declares real `[SyncVar]`s and exposes them as `IReadOnlyNetVar<T>`. Simple, but every replicated field needs Mirror code.
  - (b) A generic net-variable that sends changes through the message bus. Fully reusable, but it reinvents SyncVar, so we'd need to handle late joiners and the initial state ourselves.
- Also lists and dictionaries (`SyncList`, `SyncDictionary`), as `IReadOnlyNetList<T>` (events Added, Removed, Replaced, Cleared) and `INetList<T>` (authority-only Add, Insert, RemoveAt, Set, Clear). Same two options. A dictionary version waits until a game needs one.

**Open question:** (a) or (b). (a) is faster to ship and uses Mirror's tested code. (b) is what makes game-specific state reusable without per-game Mirror code.

---

## 8. Spawning: `ISpawner` (with the first gameplay that spawns things)

```csharp
public interface ISpawner
{
    GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot,
                     IGamePlayer owner = null, Action<GameObject> setup = null); // authority only
    void Despawn(GameObject obj);                                                // authority only
    event Action<GameObject> Spawned;     // every machine, once
    event Action<GameObject> Despawned;
}

[CreateAssetMenu] public class SpawnablePrefabs : ScriptableObject { public List<GameObject> Prefabs; }
```

| | Local | Mirror |
| --- | --- | --- |
| `Spawn` | `Instantiate`, then `setup` | `Instantiate`, then `setup`, then `NetworkServer.Spawn(obj, ownerConn)` |
| prefab registration | checks the prefab is in `SpawnablePrefabs` | registers every `SpawnablePrefabs` entry with Mirror at startup, on host and clients |
| player prefabs | spawned on join | Mirror spawns them on connect, then the adapter registers them (section 1) |

**How syncing is ensured.** Mirror does the replication: `NetworkServer.Spawn` creates the object on every client, including late joiners. Our job is to make it impossible to bypass and to make setup mistakes fail loudly:

| How it breaks | Guard |
| --- | --- |
| A client spawns something, so it exists only on that machine | `Spawn`/`Despawn` only work on the authority. Elsewhere they log an error and do nothing. A client sends an intent ("drop item"), and the host spawns. |
| The prefab isn't registered, so clients can't create it | One shared `SpawnablePrefabs` asset. The adapter registers it everywhere, and `Spawn` rejects prefabs not on the list. |
| The prefab has no `NetworkIdentity` | An editor check on the `SpawnablePrefabs` list, plus a runtime error when spawning with Mirror. |
| The host sets up the object after spawning, so clients get defaults | Use the `setup` callback, which runs **before** the network spawn, so SyncVar values go out with the spawn message. Plain (non-synced) fields set there still won't reach clients; documented. |
| `Object.Destroy` on a networked object leaves ghosts on clients | The rule is to always use `Despawn`. The Mirror adapter logs an error when a spawned object is destroyed any other way. |
| A message refers to a spawned object by GameObject, which means nothing on another machine | Refer to it by `NetObjectId` (section 4). Spawned objects implement `INetObject`. |
| Clients never hear about new objects | `Spawned`/`Despawned` fire on every machine, raised from the object's client start and stop callbacks. The host fires them once, not twice. |

**The local spawner enforces the same rules** (authority only, listed prefabs only, `setup` callback). Mistakes then show up in couch play, before anyone plays online.

**Test:** a PlayMode test runs a Mirror host and client in one process. It spawns on the host and asserts the object appears on the client with its `setup` values. Runs in CI.

---

## 9. Scene flow: `ISceneFlow` (later, with the game-flow state machine)

```csharp
public interface ISceneFlow
{
    void LoadScene(string sceneName);                  // authority only; all machines follow
    event Action<string> SceneLoadStarted;
    event Action<string> SceneLoaded;                  // safe to spawn / start
}
```

- **Local:** `SceneManager.LoadSceneAsync`.
- **Mirror:** `NetworkManager.ServerChangeScene`, plus the client scene callbacks.

---

## 10. Session lifecycle and connections (later, with lobby / Steam)

```csharp
public interface IGameSession   // extends section 3
{
    void StartLocal();              // couch play, no network
    void Host();                    // host + client
    void Join(string address);      // or a lobby id once Steam is in
    void Leave();
    event Action Started;
    event Action Stopped;
    event Action<string> Disconnected;   // reason, for UI
}
```

- Peers connecting and leaving are already covered by `PlayerAdded` / `PlayerRemoved`. Connections themselves are never exposed.
- The transport (KCP, Steam) is a Mirror implementation detail, chosen per game.

---

## 11. Time: `IGameClock` (with the first synced timer)

```csharp
public interface IGameClock
{
    double Time { get; }   // same value on all machines, within latency
}
```

- **Local:** `Time.timeAsDouble`.
- **Mirror:** `NetworkTime.time`.
- **Use for:** round timers and cooldowns that every client must agree on.

---

## 12. Serialization: `INetSerializable` (decide before sections 5–7)

Mirror's code generator (Weaver) only creates readers and writers for types in assemblies that reference Mirror. Our intents and messages live in Mirror-free assemblies, so Mirror can't serialize them automatically.

```csharp
// Named per type, not overloaded, so a write and its read can't silently pick different types.
public interface INetWriter { void WriteInt(int v); void WriteFloat(float v); void WriteString(string v); /* bool, byte, uint, long, double, Vector2/3, Quaternion, Color32, PlayerId, NetObjectId */ }
public interface INetReader { int ReadInt(); float ReadFloat(); string ReadString(); /* ... */ }

public interface INetSerializable
{
    void Serialize(INetWriter writer);
    void Deserialize(INetReader reader);
}
```

- **Local:** never serializes, because the struct is passed directly.
- **Mirror:** `INetWriter` / `INetReader` wrap `NetworkWriter` / `NetworkReader`. One wrapper message carries a type id and the payload.
- **Cost:** each intent or message writes about 5 lines of `Write`/`Read`. Possible later: a source generator to write them.
- **Type ids:** we need a stable id per message type that's the same on all builds, e.g. a hash of the full type name, checked for collisions at startup.
- **Alternative:** `Assets`-side code that references Mirror declares the real `NetworkMessage`s per game. That's rejected, because it isn't reusable.

---

## 13. Transform and animation sync: `IMotionSync`, `IAnimatorSync` (with the first moving / animated networked object)

The Mirror components (`NetworkTransform`, `NetworkRigidbody`, `NetworkAnimator`) stay on the prefabs and do the actual syncing. Most of it is automatic: gameplay keeps setting `transform.position` and `animator.SetFloat/SetBool/SetInteger` as usual.

**Expected (to verify in the Sandbox):** these components sit idle when no server or client is running, so the same prefab works in couch play and no Mirror prefab variants are needed. A game that never uses Mirror simply doesn't add them.

Two things do leak into gameplay code, so each gets a thin wrapper. The local-or-Mirror check happens once, inside the wrapper component:

1. **Animator triggers aren't synced.** `animator.SetTrigger` plays only on one machine. Mirror needs `networkAnimator.SetTrigger`.
2. **Movement authority and teleporting.** Only the side with authority may move a synced object (the owner for client authority, the host for server authority). A teleport has to go through Mirror's teleport/reset call, or remote players see the object slide across the map.

```csharp
public interface IAnimatorSync
{
    Animator Animator { get; }          // for SetFloat/SetBool/SetInteger, which sync automatically
    void SetTrigger(string name);
    void SetTrigger(int id);           // Animator.StringToHash
    void ResetTrigger(string name);
    void ResetTrigger(int id);
}

public interface IMotionSync
{
    bool HasMovementAuthority { get; }  // may this machine move the object?
    void Teleport(Vector3 pos, Quaternion rot);  // snap, don't interpolate
}
```

| | Local (gameplayer package) | Mirror (net.mirror package) |
| --- | --- | --- |
| `SetTrigger` / `ResetTrigger` | `animator.SetTrigger` | `networkAnimator.SetTrigger` |
| `HasMovementAuthority` | always `true` | read from the `NetworkTransform`: owner (client authority) or `isServer` (server authority) |
| `Teleport` | set position and rotation | Mirror's teleport/reset API |

**Rule:** gameplay never calls `animator.SetTrigger` directly, and only moves synced objects when `HasMovementAuthority` is true. Player movement scripts are only enabled on local players anyway, so in practice this mostly matters for props and physics objects.

### Still not abstracted
- **Client prediction / lag compensation:** too game-specific. Revisit if the physics carry system needs it.
- **Interest management / visibility.**
- **The transport.**
- **`NetworkTransform` / `NetworkAnimator` settings** (sync rate, interpolation, which parameters are synced). These are configured per prefab.

---

## Local-only (not networking, listed for completeness)

- `IPlayerActions`, device pairing and join/leave input: the Input plugin.
- Camera and viewport layout: ScreenSplitter (uses section 2 only).
- Look raycast and interaction prompts: the Interaction plugin.

---

## Open questions

1. **Replicated state (section 7):** real SyncVars in each adapter (a), or a generic net-var over messages (b)?
2. **Local intent timing:** should `LocalIntentSink` call the handler immediately or queue it to the next frame? Immediate is simpler. Queued behaves more like the network, which catches "it works locally, breaks online" order bugs early.
3. **Serialization (section 12):** hand-written `Write`/`Read`, or invest in a source generator?
4. **Host as player:** on the host, `SendToAll` also reaches the host's own local players. Confirm that every handler is safe to run on the host.
5. **Authority validation:** besides overriding `from`, should the intent pipeline offer a standard "can this player do this?" hook (range checks, ownership)?
6. ~~**Package split**~~ **Decided:** all interfaces and the local implementation go in `com.couchcat.net`; the Mirror implementation in `com.couchcat.net.mirror`.

## Order

| When | Sections |
| --- | --- |
| GamePlayer issue (now) | 1, 2 |
| Decide before Interaction | 12, open questions 1, 2, 6 |
| With Interaction | 3, 4, 5, 6 |
| As features need them | 7, 8, 11, 13 |
| Game flow / lobby | 9, 10 |
| Mirror adapter (`net.mirror`) | implements each section as it lands |
