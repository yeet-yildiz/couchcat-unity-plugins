using System;
using System.Collections.Generic;

namespace CouchCat.Net
{
    /// <summary>
    /// Every player in the game, local and remote. Gameplay code reads it; implementations write it.
    /// </summary>
    public interface IPlayerRegistry
    {
        /// <summary>
        /// All players, in the order they were added.
        /// Iterate with <c>for (int i = 0; i &lt; Players.Count; i++)</c>: <c>foreach</c> over
        /// this interface boxes the enumerator and allocates every time.
        /// </summary>
        IReadOnlyList<IGamePlayer> Players { get; }

        /// <summary>Raised after a player was added.</summary>
        event Action<IGamePlayer> PlayerAdded;

        /// <summary>Raised after a player was removed.</summary>
        event Action<IGamePlayer> PlayerRemoved;

        /// <summary>Finds a player by id. Does not allocate.</summary>
        bool TryGet(PlayerId id, out IGamePlayer player);

        /// <summary>
        /// Called by the player implementation when the player comes into existence on this
        /// machine. Returns false, and changes nothing, if the id is <see cref="PlayerId.None"/>
        /// or already registered. The registry never assigns ids.
        /// </summary>
        bool TryAdd(IGamePlayer player);

        /// <summary>
        /// Called by the player implementation when the player goes away on this machine.
        /// Returns false if the player was not registered.
        /// </summary>
        bool Remove(IGamePlayer player);
    }
}
