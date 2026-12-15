# AGENTS.md: rules for this game

This game uses the CouchCat packages ([repo](https://github.com/yeet-yildiz/couchcat-unity-plugins)). These rules keep it compatible with them: seamless host migration, couch play and online from one code base, and saves that survive. Copy this file and a `CLAUDE.md` containing `@AGENTS.md` into the game repo. Rules marked **planned** describe a package that is not released yet; follow the intent now.

**P#, D#** refer to pitfalls and decisions defined in [issue #10](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/10).

- **1. Install.** Pin every CouchCat package, including dependencies, to the same `vX.Y.Z` tag. Never `#main` once a release exists. Source: [README, Installing a plugin](https://github.com/yeet-yildiz/couchcat-unity-plugins/blob/main/README.md#installing-a-plugin).
- **2. Authority state.** Anything the authority decides reads time from `IGameClock` (`ISessionTime`, planned, [#13](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/13)) and randomness from `NetRandom` (planned, [#16](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/16)). Never `UnityEngine.Random`, `Time.time` or a coroutine for a game phase: that state cannot be serialized, so a host handover cannot continue it. Source: P11, P13.
- **3. No `Find*`, no singletons.** Get services from the session bootstrap (planned, [#14](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/14)) and pass them in. Source: P10.
- **4. Events.** Use `SafeEvent<T>` (planned, [#11](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/11)). Until it exists, guard each subscriber, and write no bare `?.Invoke(`. Source: P1.
- **5. Content by key.** Refer to content with `ContentKey` (planned, [#11](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/11), [#15](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/15)). Never send enum values over the network, and never load by name with `Resources.Load`. Source: P14.
- **6. Two kinds of owner.** A net owner is who controls an object this moment. Item ownership (who holds or owns the thing in the game) is game state. Keep them separate. Source: [#13](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/13).
- **7. Network calls.** Clients ask with intents, the authority tells clients with messages, and anything a late joiner needs is replicated state. Check `IsAuthority` and `IsLocal`, never Mirror's `isServer` or `isLocalPlayer`. No Mirror types in gameplay code. Source: [docs/NETWORK-INTERFACES.md](https://github.com/yeet-yildiz/couchcat-unity-plugins/blob/main/docs/NETWORK-INTERFACES.md).
- **8. Run the tests.** Run EditMode and PlayMode before every push. Copy `scripts/run-tests.ps1` or `.sh` from the package repo and point it at this project. Source: P7, P17.
- **9. Small PRs, docs with the change.** About 400 lines of code per PR, and update the docs in the same PR. Source: P9, P15.
