using System;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// Creates and destroys objects so every machine has them. Replaces
    /// <c>NetworkServer.Spawn</c> and <c>NetworkServer.Destroy</c>.
    /// </summary>
    /// <remarks>
    /// Rules, enforced by every implementation including the local one:
    /// <list type="bullet">
    /// <item><see cref="Spawn"/> and <see cref="Despawn"/> are authority only. Elsewhere they log an
    /// error and do nothing. A client that wants something spawned sends an intent.</item>
    /// <item>The prefab must be listed in the session's <see cref="SpawnablePrefabs"/> and have a
    /// <see cref="NetObject"/> component on its root. It is what spawners assign the id and owner
    /// through, so another <see cref="INetObject"/> implementation isn't enough.</item>
    /// <item>Every spawned object is registered as an <see cref="INetObject"/>. Refer to it across
    /// machines by <see cref="NetObjectId"/>, never by GameObject.</item>
    /// <item>Never <c>Object.Destroy</c> a spawned object: always <see cref="Despawn"/> it.</item>
    /// </list>
    /// </remarks>
    public interface ISpawner
    {
        /// <summary>
        /// Authority only. Creates <paramref name="prefab"/> on every machine, including players
        /// who join later.
        /// </summary>
        /// <param name="owner">The owning player, or <see cref="PlayerId.None"/> for the authority.</param>
        /// <param name="setup">
        /// Runs on the authority after instantiation and before the object is sent to other
        /// machines, so replicated values set here arrive with it. Non-replicated fields set
        /// here stay on the authority.
        /// </param>
        /// <returns>
        /// The instance, or null if the call was rejected: not the authority, prefab not listed, or no
        /// <see cref="NetObject"/> on the prefab's root. Each rejection logs an error.
        /// </returns>
        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation,
                         PlayerId owner = default, Action<GameObject> setup = null);

        /// <summary>Authority only. Destroys the object on every machine.</summary>
        void Despawn(GameObject instance);

        /// <summary>
        /// Raised once on every machine (the host included) after an object was spawned there.
        /// Not replayed for objects that already exist: use <see cref="IReadOnlyNetObjectRegistry.Objects"/>.
        /// </summary>
        event Action<GameObject> Spawned;

        /// <summary>Raised once on every machine before a spawned object is destroyed there.</summary>
        event Action<GameObject> Despawned;
    }
}
