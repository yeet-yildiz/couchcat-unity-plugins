using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// Movement rules for a synced object. The syncing itself is done by the network component on
    /// the prefab (Mirror's <c>NetworkTransform</c>); this covers what leaks into gameplay code.
    /// </summary>
    /// <remarks>Rule: only move a synced object while <see cref="HasMovementAuthority"/> is true.</remarks>
    public interface IMotionSync
    {
        /// <summary>
        /// This machine may move the object: the owner (client authority) or the authority
        /// (server authority). Always true in local play.
        /// </summary>
        bool HasMovementAuthority { get; }

        /// <summary>
        /// Moves the object instantly on every machine, without interpolating (respawn, portals).
        /// Requires <see cref="HasMovementAuthority"/>: otherwise it logs an error and does nothing.
        /// </summary>
        void Teleport(Vector3 position, Quaternion rotation);
    }
}
