# CouchCat Unity Plugins: Systems Plan

Shared, reusable systems for all CouchCat games. Every game imports these packages instead of rebuilding networking, players, split screen, input and interaction from scratch.

Status: `com.couchcat.core` is complete for now: events, content keys, the byte codec, teardown, logging and the snapshot interface. `com.couchcat.net` has its interfaces and the local (couch play) implementation. `com.couchcat.splitscreen` is a scaffold. The plan is tracked in issues #10 to #26.

---

## Locked decisions

| Topic | Decision |
| --- | --- |
| Repo | `yeet-yildiz/couchcat-unity-plugins`, public |
| Repo layout | One repo, one UPM package per plugin under `Packages/`, each installable by its own git URL |
| Network seam | Gameplay only talks to the interfaces in `com.couchcat.net`. The local implementation (same package) and the Mirror implementation (`com.couchcat.net.mirror`) are interchangeable, and both are reusable across games |
| Net rollout | Three PRs: interfaces, then local (fake) implementation, then Mirror implementation |
| Players | `IGamePlayer` is designed fresh for new games, in `com.couchcat.net`. The `bjm` GamePlayer is reference only (too game-specific to extract) |
| Local players | Up to 4 per machine, each with a *local player index* (not "seat", which is a table seat in bjm). "Is this player at my screen?" is answered by the local player registry, never by a flag on the player |
| `gameplayer` package | Removed: its contents moved to `com.couchcat.net` |
| Local multiplayer | Every game supports couch play. Split screen for every local player, in local play and online |
| Input | Gamepad support from day one. Keyboard and mouse is just another device |
| Interaction | Interface-based, with look methods (`OnLookEnter`, `OnLookExit`) and interactions that run on the authority through intents |
| Workflow | `main` is protected. All work goes through issues and PRs, with CI required to pass |
| Test project | `Sandbox/` is a local Unity project, git-ignored, never pushed. CI generates its own throwaway project |

---

## Repo layout

```
couchcat-unity-plugins/
  Packages/
    com.couchcat.core/          events, content keys, byte codec, teardown, logging; every package may depend on it
    com.couchcat.net/           network-agnostic interfaces + local implementation; depends on core
    com.couchcat.splitscreen/   depends on net
    (next) com.couchcat.net.mirror
    (later) com.couchcat.input, com.couchcat.interaction
  docs/NETWORK-INTERFACES.md    design and rationale for com.couchcat.net
  docs/game-repo/AGENTS.md      rules to copy into a game repo
  scripts/                      run-tests (EditMode + PlayMode), new_package.py
  AGENTS.md, CLAUDE.md          rules for agents working in this repo
  Sandbox/                      local Unity 6000.3.23f1 project, git-ignored
  .github/                      CI workflow and scripts
  SYSTEMS.md
```

Each plugin has its own asmdef so dependencies stay explicit. No plugin except `net.mirror` may reference Mirror (CI checks this, along with the other dependency rules in [AGENTS.md](AGENTS.md)). Packages installed from git are read-only, so `.meta` files must be committed.

### Installing in a game

`Packages/manifest.json`, pinned to a release tag (no release yet: use `#main` until the first one). Unity can't pull git dependencies automatically, so list every plugin a game needs, including dependencies:

```json
"com.couchcat.core": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.core#<tag>",
"com.couchcat.net": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.net#<tag>",
"com.couchcat.splitscreen": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.splitscreen#<tag>"
```

### Developing plugins alongside a game

Git-installed packages are read-only (`Library/PackageCache`). While changing a plugin, point the game (or `Sandbox/`) at the local path, then switch back to a tag once it's stable:

```json
"com.couchcat.net": "file:../couchcat-unity-plugins/Packages/com.couchcat.net"
```

### Mirror dependency

In Blackjack Mayhem, Mirror is copied into `Assets/Mirror` rather than installed as a package. So `net.mirror` can't declare it in `package.json`: it references Mirror's asmdef by name, and its README says "install Mirror first".

---

## Systems

### 0. Core (`com.couchcat.core`)

What the other packages share, so they don't each solve it again: events that survive a throwing subscriber, a re-entrancy guard, stable content keys, a byte codec that net's serialization builds on, session teardown, one log format, and the snapshot interface that saves will use. It depends on nothing but Unity. Details: [core README](Packages/com.couchcat.core/README.md).

### 1. Networking and players (`com.couchcat.net`)

Everything gameplay needs from "the network", Mirror-free: players, local players, authority, intents (replace `[Command]`), messages (replace `[ClientRpc]`/`[TargetRpc]`), replicated state (replaces `[SyncVar]`), spawning, scenes, time, serialization, and transform/animation sync.

Full design, Mirror mapping and open questions: [docs/NETWORK-INTERFACES.md](docs/NETWORK-INTERFACES.md). The exact contract is the XML docs in the package.

### 2. Split screen (`com.couchcat.splitscreen`)

Lays out one viewport per local player (1 to 4) from `IReadOnlyLocalPlayerRegistry`, and routes each player's HUD and prompts to their own viewport. It doesn't care whether the session is local or online: online, only the players at this screen are local players.

Bonus: local multiplayer support also enables Steam Remote Play Together, so friends can play online without our netcode.

### 3. Input (`com.couchcat.input`, later; sketch)

Built on Unity's Input System. One action map, devices paired per local player through `InputUser`. Gameplay reads an interface, never devices:

```csharp
public interface IPlayerActions {
    Vector2 Move { get; }
    Vector2 Look { get; }
    event Action Interact, Primary, Secondary, Drop;
    InputDeviceKind ActiveDevice { get; } // for button prompt icons
}
```

Includes join and leave for local players ("press Start to join"), which adds and removes local players in the local player registry, and assigning devices to them.

### 4. Interaction (`com.couchcat.interaction`, later; sketch)

```csharp
public interface IInteractable {
    bool CanInteract(IGamePlayer player);
    string GetPrompt(IGamePlayer player);   // "Pick up", "Open"
    void OnLookEnter(ILocalPlayer looker);   // local visuals only
    void OnLookExit(ILocalPlayer looker);    // local visuals only
}
```

Each local player has an `Interactor` that:
1. Raycasts from that local player's camera.
2. Tracks the current look target and fires `OnLookEnter` / `OnLookExit`.
3. On `IPlayerActions.Interact`, sends an `Interact` intent (with the target's `NetObjectId`) through `IIntentSink`. The authority's intent handler validates it and runs the interaction.
4. Feeds `GetPrompt` and `ActiveDevice` to the prompt UI so it shows the right button.

Looking is local. Effects run on the authority.

---

## Open questions

- [x] Package namespace: `com.couchcat.*`
- [x] GitHub org and repo name: `yeet-yildiz/couchcat-unity-plugins`
- [x] How Mirror is installed in Blackjack Mayhem: copied into `Assets/Mirror`
- [x] Which members `IGamePlayer` has: see `com.couchcat.net`
- [x] Versioning: one repo-wide tag `vX.Y.Z`, and every package version equal to it (issue #10)
- [ ] Networking open questions: see [docs/NETWORK-INTERFACES.md](docs/NETWORK-INTERFACES.md#open-questions)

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
