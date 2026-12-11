using System;
using System.Collections.Generic;

namespace CouchCat.Net
{
    /// <summary>
    /// Every player in the game, local and remote. This is what gameplay code and other plugins get.
    /// </summary>
    public interface IReadOnlyPlayerRegistry
    {
        /// <summary>
        /// All players, in the order they were added.
        /// Iterate with <c>for (int i = 0; i &lt; Players.Count; i++)</c>: <c>foreach</c> over
        /// this interface boxes the enumerator and allocates every time.
        /// </summary>
        IReadOnlyList<IGamePlayer> Players { get; }

        /// <summary>Raised after a player was added. Not replayed: read <see cref="Players"/> for players that already exist.</summary>
        event Action<IGamePlayer> PlayerAdded;

        /// <summary>Raised after a player was removed. Drop references to it here.</summary>
        event Action<IGamePlayer> PlayerRemoved;

        /// <summary>Finds a player by id. Does not allocate.</summary>
        bool TryGet(PlayerId id, out IGamePlayer player);
    }

    /// <summary>
    /// The writable registry, for player implementations only. Hand gameplay code the
    /// <see cref="IReadOnlyPlayerRegistry"/> so it can't add or remove players.
    /// </summary>
    public interface IPlayerRegistry : IReadOnlyPlayerRegistry
    {
        /// <summary>
        /// Called when the player comes into existence on this machine, before any local player for
        /// it is added to the local player registry. Returns false, and changes
        /// nothing, if the id is <see cref="PlayerId.None"/> or already registered. The registry
        /// never assigns ids: the implementation does, so they match on every machine.
        /// </summary>
        bool TryAdd(IGamePlayer player);

        /// <summary>
        /// Called when the player goes away on this machine, before it is destroyed and after its
        /// local player (if any) was removed from the local player registry, so a registered local
        /// player's <see cref="ILocalPlayer.Player"/> is always registered too.
        /// Returns false if the player was not registered.
        /// </summary>
        bool Remove(IGamePlayer player);
    }
}
