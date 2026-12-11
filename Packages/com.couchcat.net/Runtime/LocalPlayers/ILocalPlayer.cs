using System;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// A player sitting at this screen: the local player's GameObject, what Mirror calls
    /// <c>isLocalPlayer</c>, except there can be up to
    /// <see cref="IReadOnlyLocalPlayerRegistry.MaxLocalPlayers"/> per machine. Only exists on the
    /// machine the player plays on.
    /// </summary>
    /// <remarks>
    /// <para>Its local player index is owned by the registry, so any class can implement this,
    /// including a game's own networked player.</para>
    /// <para>Lifetime: valid from <see cref="IReadOnlyLocalPlayerRegistry.LocalPlayerAdded"/> until
    /// <see cref="IReadOnlyLocalPlayerRegistry.LocalPlayerRemoved"/>. Implementations remove
    /// themselves before they are destroyed, the same rule as <see cref="IGamePlayer"/>.</para>
    /// </remarks>
    public interface ILocalPlayer
    {
        GameObject GameObject { get; }

        /// <summary>The camera this player sees through. Split screen lays these out.</summary>
        Camera Camera { get; }

        /// <summary>Optional per-player UI root, routed to this player's viewport. May be null.</summary>
        Canvas Hud { get; }

        /// <summary>The player this local player controls. Never null while the local player is registered.</summary>
        IGamePlayer Player { get; }

        /// <summary>Raised when <see cref="Camera"/> or <see cref="Hud"/> is swapped (respawn, spectating).</summary>
        event Action<ILocalPlayer> ViewChanged;
    }
}
