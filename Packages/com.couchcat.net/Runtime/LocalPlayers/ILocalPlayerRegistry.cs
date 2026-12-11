using System;
using System.Collections.Generic;

namespace CouchCat.Net
{
    /// <summary>
    /// The players at this screen, each with a local player index (0 to <see cref="MaxLocalPlayers"/> - 1).
    /// Replaces Mirror's <c>isLocalPlayer</c> checks and <c>NetworkClient.localPlayer</c>.
    /// </summary>
    /// <remarks>
    /// Same term as Unity's <c>PlayerInput.playerIndex</c>. Not called "seat", which means a table seat in bjm.
    /// </remarks>
    public interface ILocalPlayerRegistry
    {
        /// <summary>The most local players at once (4).</summary>
        int MaxLocalPlayers { get; }

        /// <summary>
        /// Current local players, in the order they were added (not by index).
        /// Iterate with <c>for</c>, not <c>foreach</c>, to avoid allocating.
        /// </summary>
        IReadOnlyList<ILocalPlayer> LocalPlayers { get; }

        /// <summary>Raised after a local player was added, with its local index.</summary>
        event Action<ILocalPlayer, int> LocalPlayerAdded;

        /// <summary>Raised after a local player was removed, with the index it had.</summary>
        event Action<ILocalPlayer, int> LocalPlayerRemoved;

        /// <summary>
        /// Called by the implementation when a player starts being played at this screen.
        /// Gives it the lowest free local index. Returns false, and changes nothing, when all
        /// indices are taken or the player is already added.
        /// </summary>
        bool TryAdd(ILocalPlayer player, out int localIndex);

        /// <summary>Frees the player's index. Returns false if it was not added.</summary>
        bool Remove(ILocalPlayer player);

        /// <summary>The local index of a local player. Does not allocate.</summary>
        bool TryGetLocalIndex(ILocalPlayer player, out int localIndex);

        /// <summary>The local player controlling <paramref name="player"/>, if it is played at this screen. Does not allocate.</summary>
        bool TryGetLocalPlayer(IGamePlayer player, out ILocalPlayer localPlayer);

        /// <summary>True if <paramref name="player"/> is played at this screen. Does not allocate.</summary>
        bool IsLocal(IGamePlayer player);
    }
}
