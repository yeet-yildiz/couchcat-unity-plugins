# CouchCat Framework: Systems Plan

Shared, reusable systems for all CouchCat games. Every game imports these packages instead of rebuilding input, players, interaction and networking from scratch.

Status: planning. Nothing here is implemented yet.

---

## Locked decisions

| Topic | Decision |
| --- | --- |
| Repo | `yeet-yildiz/couchcat-unity-plugins`, public |
| Repo layout | One repo, one UPM package per plugin under `Packages/`, each installable by its own git URL |
| Starting packages | `com.couchcat.net`: every network-agnostic interface plus the local implementation ([docs/NETWORK-INTERFACES.md](docs/NETWORK-INTERFACES.md)). `com.couchcat.net.mirror`: the Mirror implementation, reusable across games. Then `com.couchcat.splitscreen` (built on `ILocalPlayerRegistry`). Input and Interaction come later |
| Net rollout | Three PRs: interfaces, then local (fake) implementation, then Mirror implementation |
| Workflow | `main` is protected. All work goes through issues and PRs, with CI required to pass |
| Test project | `Sandbox/` is a local Unity project, git-ignored, never pushed. CI generates its own throwaway project |
| GamePlayer | Designed fresh for new games. The `bjm` GamePlayer is reference only (too game-specific to extract) |
| Network seam | Abstraction layer (option A): gameplay talks to interfaces, Mirror is one implementation, local is another |
| Local multiplayer | Every game supports local couch play. Split screen when playing locally |
| Input | Gamepad support from day one. Keyboard and mouse is just another device |
| Interaction | Interface-based, with look methods (`OnLookEnter`, `OnLookExit`, `OnInteract`) |
| Players | `IGamePlayer` interface extracted from the existing GamePlayer. Mirror and local versions both implement it |

---

## Repo layout

```
couchcat-unity-plugins/
  Packages/
    com.couchcat.gameplayer/    package.json, Runtime/ (asmdef), Tests/, README
    com.couchcat.splitscreen/   package.json, Runtime/ (asmdef → gameplayer), Tests/, README
    (later) com.couchcat.input, com.couchcat.interaction, com.couchcat.net.mirror
  Sandbox/                      local Unity 6000.1.17f1 project, git-ignored
  .github/workflows/            CI
  SYSTEMS.md
```

Each plugin has its own asmdef so dependencies stay explicit. No plugin except `net.mirror` may reference Mirror. Packages installed from git are read-only, so `.meta` files must be committed.

### Installing in a game

`Packages/manifest.json`, pinned to a tag. Unity can't pull git dependencies automatically, so list every plugin a game needs, including dependencies:

```json
"com.couchcat.gameplayer": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.gameplayer#v0.1.0",
"com.couchcat.splitscreen": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.splitscreen#v0.1.0"
```

### Developing plugins alongside a game

Git-installed packages are read-only (`Library/PackageCache`). While changing a plugin, point the game (or `Sandbox/`) at the local path, then switch back to a tag once it's stable:

```json
"com.couchcat.gameplayer": "file:../couchcat-unity-plugins/Packages/com.couchcat.gameplayer"
```

### Mirror dependency

In Blackjack Mayhem, Mirror is copied into `Assets/Mirror` rather than installed as a package. So `net.mirror` can't declare it in `package.json`: it references Mirror's asmdef by name, and its README says "install Mirror first".

---

## Systems

### 1. Players (`core/Players`)

Gameplay code only ever references `IGamePlayer`, never a concrete player class.

- `MirrorGamePlayer` (in `net.mirror`): the existing GamePlayer, adapted to implement the interface.
- `LocalGamePlayer` (in `core`): same interface, no networking.

The interface members fall into three groups:

| Kind | Examples | Mirror version | Local version |
| --- | --- | --- | --- |
| State reads | health, held items, team | SyncVar-backed getters | plain fields |
| Requests | interact, drop, use item | `[Command]` that runs the shared host-side handler | calls the same handler directly |
| Local-only | camera, input, look raycast | kept out of the interface, or behind a "has local input" check | same |

Rule: no Mirror concepts (`isLocalPlayer`, `netId`, `NetworkConnection`) in the interface.

**Blocked on:** the current GamePlayer file and its main callers. The actual `IGamePlayer` is extracted from them, not guessed.

### 2. Intents (`core/Players` interface, implementations in both packages)

Requests from a player to the authority go through one seam:

```csharp
public interface IIntentSink {
    void Send(IGamePlayer from, IIntent intent); // Interact, Drop, UseItem...
}
// LocalIntentSink  (core):        calls the host-side handler directly
// MirrorIntentSink (net.mirror):  [Command] to host, host runs the same handler
```

Both paths run the same handler, so game logic exists exactly once.

### 3. Input (`core/Input`)

Built on Unity's Input System. One action map, devices paired per local player through `InputUser`. Gameplay reads an interface, never devices:

```csharp
public interface IPlayerActions {
    Vector2 Move { get; }
    Vector2 Look { get; }
    event Action Interact, Primary, Secondary, Drop;
    InputDeviceKind ActiveDevice { get; } // for button prompt icons
}
```

Includes join and leave for local players ("press Start to join") and assigning devices to players.

### 4. Interaction (`core/Interaction`)

```csharp
public interface IInteractable {
    bool CanInteract(in InteractContext ctx);
    string GetPrompt(in InteractContext ctx);   // "Pick up", "Open"
    void OnLookEnter(IGamePlayer player);        // local visuals only
    void OnLookExit(IGamePlayer player);         // local visuals only
    void OnInteract(in InteractContext ctx);     // runs on authority
}
```

Each local player has an `Interactor` that:
1. Raycasts from that player's camera.
2. Tracks the current look target and fires `OnLookEnter` / `OnLookExit`.
3. Listens to `IPlayerActions.Interact` and sends an interact intent through `IIntentSink`.
4. Feeds `GetPrompt` and `ActiveDevice` to the prompt UI so it shows the right button.

Looking is local. Effects run on the host.

### 5. Split screen (`core/SplitScreen`)

Creates and lays out one camera per local player (1 to 4), and routes each player's UI and prompts to their own viewport. Only active in local play.

Bonus: local multiplayer support also enables Steam Remote Play Together, so friends can play online without our netcode.

---

## Open questions

- [x] Package namespace: `com.couchcat.*`
- [x] GitHub org and repo name: `yeet-yildiz/couchcat-unity-plugins`
- [x] How Mirror is installed in Blackjack Mayhem: copied into `Assets/Mirror`
- [ ] Which members `IGamePlayer` has (designed fresh, see the GamePlayer issue)
- [ ] Versioning: tag per release (`v0.1.0`) for all packages together, or separately?

---

## Backlog (add what you want here)

Not in the first version on purpose. Add, cut or reorder.

- [ ] Event bus
- [ ] Save and profile system
- [ ] Input rebinding UI
- [ ] Bot players (would also implement `IGamePlayer`)
- [ ] Steam integration helpers (lobbies, Timeline markers, achievements)
- [ ] Settings menu (graphics, audio, controls)
- [ ] Scene and game-flow state machine (menu, lobby, game)
- [ ] Physics carry and hold system (heist game first, maybe shared later)
- [ ] _add more_
