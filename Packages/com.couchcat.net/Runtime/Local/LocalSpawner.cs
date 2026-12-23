using System;
using System.Collections.Generic;
using CouchCat.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="ISpawner"/> for couch play: instantiates listed prefabs, gives their
    /// <see cref="NetObject"/> an id and owner, and registers it.
    /// </summary>
    /// <remarks>
    /// <para>The prefab's root needs a <see cref="NetObject"/> component, which is what lets the spawner assign
    /// the id.</para>
    /// <para><see cref="Spawned"/> is raised before <see cref="Spawn"/> returns. A message sent
    /// afterwards is queued, so it is always delivered after <see cref="Spawned"/>.</para>
    /// <para>A spawned object destroyed without <see cref="Despawn"/> (by a scene change, for
    /// example) still raises <see cref="Despawned"/> and is unregistered.</para>
    /// <para>When the session is left, every spawned object is despawned while this machine is still
    /// the authority, so <see cref="Despawned"/> handlers can still change replicated state, send
    /// messages and despawn other objects. Messages sent then are dropped with the rest of the
    /// queue. Spawning is rejected from that point on.</para>
    /// <para>A <see cref="Spawned"/> or <see cref="Despawned"/> subscriber that throws is logged, and
    /// the others still run. The object is registered or unregistered and destroyed regardless.</para>
    /// </remarks>
    public sealed class LocalSpawner : ISpawner, IDisposable
    {
        private readonly LocalSession session;
        private readonly SpawnablePrefabs prefabs;
        private readonly INetObjectRegistry objects;
        private readonly IReadOnlyPlayerRegistry players;
        private readonly IReadOnlyLocalPlayerRegistry localPlayers;
        private readonly Dictionary<GameObject, NetObject> spawned = new Dictionary<GameObject, NetObject>();
        private readonly SafeEvent<GameObject> spawnedEvent = new SafeEvent<GameObject>();
        private readonly SafeEvent<GameObject> despawned = new SafeEvent<GameObject>();
        private readonly Action<NetObject> onDestroyedWhileSpawned;
        private uint nextId = 1;

        public LocalSpawner(LocalSession session, SpawnablePrefabs prefabs, INetObjectRegistry objects,
                            IReadOnlyPlayerRegistry players, IReadOnlyLocalPlayerRegistry localPlayers)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.prefabs = prefabs ? prefabs : throw new ArgumentNullException(nameof(prefabs));
            this.objects = objects ?? throw new ArgumentNullException(nameof(objects));
            this.players = players ?? throw new ArgumentNullException(nameof(players));
            this.localPlayers = localPlayers ?? throw new ArgumentNullException(nameof(localPlayers));
            onDestroyedWhileSpawned = OnDestroyedWhileSpawned;
            session.Ending += DespawnAll;
        }

        public event Action<GameObject> Spawned { add => spawnedEvent.Add(value); remove => spawnedEvent.Remove(value); }
        public event Action<GameObject> Despawned { add => despawned.Add(value); remove => despawned.Remove(value); }

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation,
                                PlayerId owner = default, Action<GameObject> setup = null)
        {
            if (!session.IsAuthority) return Reject("only the authority can spawn.");
            if (session.IsEnding) return Reject("the session is ending.");
            if (prefab == null) return Reject("the prefab is null.");
            if (!prefabs.Contains(prefab)) return Reject($"{prefab.name} isn't listed in {prefabs.name}.");
            // The SpawnablePrefabs check reports this in the Inspector, on entering play mode and in builds.
            if (SpawnablePrefabs.LacksNetObject(prefab)) return Reject($"{prefab.name} has no {nameof(NetObject)} component on its root.");
            if (owner.IsValid && !players.TryGet(owner, out _)) return Reject($"the owner {owner} isn't a registered player.");

            var instance = Object.Instantiate(prefab, position, rotation);
            if (setup != null)
            {
                try
                {
                    setup(instance);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    DestroyNow(instance);
                    return Reject($"the setup callback for {prefab.name} threw, so the instance was destroyed.");
                }
                if (instance == null) return Reject($"the setup callback for {prefab.name} destroyed the instance.");
            }

            var netObject = instance.GetComponent<NetObject>();
            netObject.Bind(NextFreeId(), owner, players, localPlayers, onDestroyedWhileSpawned);
            spawned.Add(instance, netObject);
            objects.TryAdd(netObject);
            spawnedEvent.Invoke(instance);
            return instance;
        }

        public void Despawn(GameObject instance)
        {
            if (!session.IsAuthority)
            {
                Log.Error(NetLog.Tag, $"Didn't despawn {Describe(instance)}: only the authority can despawn.");
                return;
            }
            if (instance == null || !spawned.TryGetValue(instance, out var netObject))
            {
                Log.Error(NetLog.Tag, $"Didn't despawn {Describe(instance)}: it wasn't spawned by this spawner, or was already despawned.");
                return;
            }
            Release(instance, netObject);
            DestroyNow(instance);
        }

        public void Dispose() => session.Ending -= DespawnAll;

        private void Release(GameObject instance, NetObject netObject)
        {
            netObject.Unbind();
            spawned.Remove(instance);
            despawned.Invoke(instance);
            objects.Remove(netObject);
        }

        // Runs from NetObject.OnDestroy, while the GameObject is still accessible.
        private void OnDestroyedWhileSpawned(NetObject netObject)
        {
            var instance = netObject.gameObject;
            if (spawned.ContainsKey(instance)) Release(instance, netObject);
        }

        private void DespawnAll()
        {
            if (spawned.Count == 0) return;
            // Keyed by GameObject: a Despawned handler may despawn or destroy others meanwhile.
            var all = new List<GameObject>(spawned.Keys);
            for (int i = 0; i < all.Count; i++)
            {
                if (!spawned.TryGetValue(all[i], out var netObject)) continue;
                Release(all[i], netObject);
                DestroyNow(all[i]);
            }
        }

        private NetObjectId NextFreeId()
        {
            while (true)
            {
                var id = new NetObjectId(nextId);
                nextId = nextId == uint.MaxValue ? 1 : nextId + 1;
                if (!objects.TryGet(id, out _)) return id;
            }
        }

        private static GameObject Reject(string reason)
        {
            Log.Error(NetLog.Tag, $"Didn't spawn: {reason}");
            return null;
        }

        private static string Describe(GameObject instance) => instance == null ? "null" : instance.name;

        // Object.Destroy isn't allowed in edit mode (Editor tests).
        private static void DestroyNow(GameObject instance)
        {
            if (Application.isPlaying) Object.Destroy(instance);
            else Object.DestroyImmediate(instance);
        }
    }
}
