using System;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// An object that exists on every machine and is not a player: doors, items, pickups.
    /// Replaces Mirror's <c>NetworkIdentity</c>, <c>isOwned</c> and authority checks.
    /// </summary>
    public interface INetObject
    {
        /// <summary>Identical on every machine.</summary>
        NetObjectId Id { get; }

        GameObject GameObject { get; }

        /// <summary>The owning player, or null when the object is owned by the authority.</summary>
        IGamePlayer Owner { get; }

        /// <summary>The owner is a local player on this machine (Mirror's <c>isOwned</c>).</summary>
        bool IsOwnedLocally { get; }

        /// <summary>Raised on every machine when <see cref="Owner"/> changes.</summary>
        event Action<INetObject> OwnerChanged;
    }

    /// <summary>Finds networked objects by id, for example when handling an intent.</summary>
    public interface INetObjectRegistry
    {
        /// <summary>Does not allocate.</summary>
        bool TryGet(NetObjectId id, out INetObject netObject);
    }
}
