using System;
using System.Collections.Generic;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// An object that exists on every machine and is not a player: doors, items, pickups.
    /// Replaces Mirror's <c>NetworkIdentity</c>, <c>isOwned</c> and authority checks.
    /// </summary>
    /// <remarks>
    /// Lifetime: valid from <see cref="IReadOnlyNetObjectRegistry.ObjectAdded"/> until
    /// <see cref="IReadOnlyNetObjectRegistry.ObjectRemoved"/>, the same rule as <see cref="IGamePlayer"/>.
    /// </remarks>
    public interface INetObject
    {
        /// <summary>Identical on every machine.</summary>
        NetObjectId Id { get; }

        GameObject GameObject { get; }

        /// <summary>
        /// The owning player's id, or <see cref="PlayerId.None"/> when the object is owned by the
        /// authority. An id rather than a reference, so a destroyed owner can't look alive.
        /// Resolve it with <see cref="IReadOnlyPlayerRegistry.TryGet"/>.
        /// </summary>
        PlayerId OwnerId { get; }

        /// <summary>The owner is a local player on this machine (Mirror's <c>isOwned</c>).</summary>
        bool IsOwnedLocally { get; }

        /// <summary>Raised on every machine when <see cref="OwnerId"/> changes.</summary>
        event Action<INetObject> OwnerChanged;
    }

    /// <summary>The networked objects that exist on this machine. This is what gameplay code gets.</summary>
    public interface IReadOnlyNetObjectRegistry
    {
        /// <summary>All current objects. Iterate with <c>for</c>, not <c>foreach</c>, to avoid allocating.</summary>
        IReadOnlyList<INetObject> Objects { get; }

        /// <summary>Raised after an object was added. Not replayed: read <see cref="Objects"/> for objects that already exist.</summary>
        event Action<INetObject> ObjectAdded;

        /// <summary>Raised after an object was removed. Drop references to it here.</summary>
        event Action<INetObject> ObjectRemoved;

        /// <summary>Does not allocate.</summary>
        bool TryGet(NetObjectId id, out INetObject netObject);
    }

    /// <summary>The writable registry, for implementations only (the spawner, networked object components).</summary>
    public interface INetObjectRegistry : IReadOnlyNetObjectRegistry
    {
        /// <summary>Returns false, and changes nothing, if the id is <see cref="NetObjectId.None"/> or already registered.</summary>
        bool TryAdd(INetObject netObject);

        /// <summary>Called before the object is destroyed. Returns false if it was not registered.</summary>
        bool Remove(INetObject netObject);
    }
}
