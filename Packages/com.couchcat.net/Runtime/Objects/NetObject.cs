using System;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// The <see cref="INetObject"/> component to put on the root of every spawnable prefab. The
    /// spawner of the running implementation assigns its id and owner, so the same prefab works
    /// in couch play and online.
    /// </summary>
    /// <remarks>
    /// Until it is spawned, <see cref="Id"/> is <see cref="NetObjectId.None"/>. That includes the
    /// spawner's <c>setup</c> callback, as with Mirror, where the id is assigned on spawn.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class NetObject : MonoBehaviour, INetObject
    {
        private NetObjectId id;
        private PlayerId ownerId;
        private IReadOnlyPlayerRegistry players;
        private IReadOnlyLocalPlayerRegistry localPlayers;
        private Action<NetObject> destroyedWhileSpawned;

        public NetObjectId Id => id;
        public GameObject GameObject => gameObject;
        public PlayerId OwnerId => ownerId;

        public bool IsOwnedLocally =>
            ownerId.IsValid && players != null
            && players.TryGet(ownerId, out var owner) && localPlayers.IsLocal(owner);

        public event Action<INetObject> OwnerChanged;

        /// <summary>
        /// Called by a spawner. <paramref name="onDestroyedWhileSpawned"/> runs if the object is
        /// destroyed without being despawned (scene change, a stray <c>Object.Destroy</c>), so the
        /// spawner can still raise its events and unregister it.
        /// </summary>
        internal void Bind(NetObjectId netObjectId, PlayerId owner,
                           IReadOnlyPlayerRegistry playerRegistry, IReadOnlyLocalPlayerRegistry localPlayerRegistry,
                           Action<NetObject> onDestroyedWhileSpawned)
        {
            id = netObjectId;
            ownerId = owner;
            players = playerRegistry;
            localPlayers = localPlayerRegistry;
            destroyedWhileSpawned = onDestroyedWhileSpawned;
        }

        /// <summary>Called by a spawner when it despawns the object, before destroying it.</summary>
        internal void Unbind() => destroyedWhileSpawned = null;

        private void OnDestroy()
        {
            var callback = destroyedWhileSpawned;
            destroyedWhileSpawned = null;
            callback?.Invoke(this);
        }
    }
}
