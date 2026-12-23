using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CouchCat.Core;

namespace CouchCat.Net
{
    /// <summary>
    /// The standard <see cref="IPlayerRegistry"/>. Has no network code, so the local and the Mirror
    /// implementations both use it.
    /// </summary>
    public sealed class PlayerRegistry : IPlayerRegistry
    {
        private readonly List<IGamePlayer> players = new List<IGamePlayer>();
        private readonly Dictionary<PlayerId, IGamePlayer> byId = new Dictionary<PlayerId, IGamePlayer>();
        private readonly ReadOnlyCollection<IGamePlayer> view;
        private readonly SafeEvent<IGamePlayer> playerAdded = new SafeEvent<IGamePlayer>();
        private readonly SafeEvent<IGamePlayer> playerRemoved = new SafeEvent<IGamePlayer>();

        public PlayerRegistry() => view = players.AsReadOnly();

        /// <inheritdoc/>
        /// <remarks>A live read-only view: it can't be cast back to a list and modified.</remarks>
        public IReadOnlyList<IGamePlayer> Players => view;

        public event Action<IGamePlayer> PlayerAdded { add => playerAdded.Add(value); remove => playerAdded.Remove(value); }
        public event Action<IGamePlayer> PlayerRemoved { add => playerRemoved.Add(value); remove => playerRemoved.Remove(value); }

        public bool TryGet(PlayerId id, out IGamePlayer player) => byId.TryGetValue(id, out player);

        public bool TryAdd(IGamePlayer player)
        {
            if (player == null || !player.Id.IsValid || byId.ContainsKey(player.Id)) return false;
            byId.Add(player.Id, player);
            players.Add(player);
            playerAdded.Invoke(player);
            return true;
        }

        public bool Remove(IGamePlayer player)
        {
            if (player == null || !byId.TryGetValue(player.Id, out var registered) || registered != player) return false;
            byId.Remove(player.Id);
            players.Remove(player);
            playerRemoved.Invoke(player);
            return true;
        }
    }
}
