using System;
using CouchCat.Core;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// The <see cref="INetObject"/> component to put on the root of every spawnable prefab. The
    /// spawner of the running implementation assigns its id and owner, so the same prefab works
    /// in couch play and online.
    /// </summary>
    /// <remarks>
    /// <para>Until it is spawned, <see cref="Id"/> is <see cref="NetObjectId.None"/>. That includes the
    /// spawner's <c>setup</c> callback, as with Mirror, where the id is assigned on spawn.</para>
    /// <para>Only spawners assign the id and owner. Their binding methods are internal and visible
    /// to the implementation assemblies of this package (the local one here, and
    /// <c>CouchCat.Net.Mirror</c>), so gameplay code can't change them. The local implementation
    /// never changes an owner after spawning. Online, the Mirror implementation raises
    /// <see cref="OwnerChanged"/> when ownership moves.</para>
    /// <para>A spawned object destroyed by a scene change or a stray <c>Object.Destroy</c> tells its
    /// spawner, which still raises <c>Despawned</c> and unregisters it. While the application quits
    /// (in the Editor: when leaving play mode), it doesn't: other objects may already be gone, so
    /// handlers would only throw <c>MissingReferenceException</c>.</para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class NetObject : MonoBehaviour, INetObject
    {
        private static bool quitting;

        private readonly SafeEvent<INetObject> ownerChanged = new SafeEvent<INetObject>();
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

        public event Action<INetObject> OwnerChanged { add => ownerChanged.Add(value); remove => ownerChanged.Remove(value); }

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

        /// <summary>
        /// Called by an implementation when ownership moves. Raises <see cref="OwnerChanged"/> if
        /// <paramref name="owner"/> differs from <see cref="OwnerId"/>. A subscriber that throws is
        /// logged, and the others still run.
        /// </summary>
        internal void SetOwner(PlayerId owner)
        {
            if (owner == ownerId) return;
            ownerId = owner;
            ownerChanged.Invoke(this);
        }

        private void OnDestroy()
        {
            var callback = destroyedWhileSpawned;
            destroyedWhileSpawned = null;
            if (!quitting) callback?.Invoke(this); // unguarded: one internal callback, not an event
        }

        // Statics survive entering play mode when domain reload is off, so reset here.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQuitting()
        {
            quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        private static void OnQuitting() => quitting = true;
    }
}
