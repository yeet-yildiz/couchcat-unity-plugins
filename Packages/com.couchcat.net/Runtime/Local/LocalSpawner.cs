using System;
using System.Collections.Generic;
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
    /// the id. Another <see cref="INetObject"/> implementation is rejected with an error.</para>
    /// <para><see cref="Spawned"/> is raised before <see cref="Spawn"/> returns. A message sent
    /// afterwards is queued, so it is always delivered after <see cref="Spawned"/>.</para>
    /// <para>A spawned object destroyed without <see cref="Despawn"/> (by a scene change, for
    /// example) still raises <see cref="Despawned"/> and is unregistered. When the session stops,
    /// every spawned object is despawned.</para>
    /// </remarks>
    public sealed class LocalSpawner : ISpawner, IDisposable
    {
        private readonly IGameSession session;
        private readonly SpawnablePrefabs prefabs;
        private readonly INetObjectRegistry objects;
        private readonly IReadOnlyPlayerRegistry players;
        private readonly IReadOnlyLocalPlayerRegistry localPlayers;
        private readonly Dictionary<GameObject, NetObject> spawned = new Dictionary<GameObject, NetObject>();
        private readonly Action<NetObject> onDestroyedWhileSpawned;
        private uint nextId = 1;

        public LocalSpawner(IGameSession session, SpawnablePrefabs prefabs, INetObjectRegistry objects,
                            IReadOnlyPlayerRegistry players, IReadOnlyLocalPlayerRegistry localPlayers)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.prefabs = prefabs ? prefabs : throw new ArgumentNullException(nameof(prefabs));
            this.objects = objects ?? throw new ArgumentNullException(nameof(objects));
            this.players = players ?? throw new ArgumentNullException(nameof(players));
            this.localPlayers = localPlayers ?? throw new ArgumentNullException(nameof(localPlayers));
            onDestroyedWhileSpawned = OnDestroyedWhileSpawned;
            session.Stopped += DespawnAll;
        }

        public event Action<GameObject> Spawned;
        public event Action<GameObject> Despawned;

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation,
                                PlayerId owner = default, Action<GameObject> setup = null)
        {
            if (!session.IsAuthority) return Reject("only the authority can spawn.");
            if (prefab == null) return Reject("the prefab is null.");
            if (!prefabs.Contains(prefab)) return Reject($"{prefab.name} isn't listed in {prefabs.name}.");
            if (!prefab.TryGetComponent(out INetObject _)) return Reject($"{prefab.name} has no INetObject component on its root.");
            if (!prefab.TryGetComponent(out NetObject _))
                return Reject($"{prefab.name} implements INetObject with its own component; add a {nameof(NetObject)} component instead, so the spawner can assign its id.");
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
            Spawned?.Invoke(instance);
            return instance;
        }

        public void Despawn(GameObject instance)
        {
            if (!session.IsAuthority)
            {
                Debug.LogError($"Didn't despawn {Describe(instance)}: only the authority can despawn.");
                return;
            }
            if (instance == null || !spawned.TryGetValue(instance, out var netObject))
            {
                Debug.LogError($"Didn't despawn {Describe(instance)}: it wasn't spawned by this spawner, or was already despawned.");
                return;
            }
            Release(instance, netObject);
            DestroyNow(instance);
        }

        public void Dispose() => session.Stopped -= DespawnAll;

        private void Release(GameObject instance, NetObject netObject)
        {
            netObject.Unbind();
            spawned.Remove(instance);
            Despawned?.Invoke(instance);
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
            Debug.LogError($"Didn't spawn: {reason}");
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
