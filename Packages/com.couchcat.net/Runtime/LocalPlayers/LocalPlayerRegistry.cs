using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CouchCat.Core;

namespace CouchCat.Net
{
    /// <summary>
    /// The standard <see cref="ILocalPlayerRegistry"/>: up to <see cref="Max"/> local players, each
    /// on the lowest free local player index. Has no network code, so the local and the Mirror
    /// implementations both use it.
    /// </summary>
    public sealed class LocalPlayerRegistry : ILocalPlayerRegistry
    {
        /// <summary>The most local players at once.</summary>
        public const int Max = 4;

        private readonly ILocalPlayer[] byIndex = new ILocalPlayer[Max];
        private readonly List<ILocalPlayer> ordered = new List<ILocalPlayer>(Max);
        private readonly ReadOnlyCollection<ILocalPlayer> view;
        private readonly SafeEvent<ILocalPlayer, int> localPlayerAdded = new SafeEvent<ILocalPlayer, int>();
        private readonly SafeEvent<ILocalPlayer, int> localPlayerRemoved = new SafeEvent<ILocalPlayer, int>();

        public LocalPlayerRegistry() => view = ordered.AsReadOnly();

        public int MaxLocalPlayers => Max;

        /// <inheritdoc/>
        /// <remarks>A live read-only view: it can't be cast back to a list and modified.</remarks>
        public IReadOnlyList<ILocalPlayer> LocalPlayers => view;

        public event Action<ILocalPlayer, int> LocalPlayerAdded { add => localPlayerAdded.Add(value); remove => localPlayerAdded.Remove(value); }
        public event Action<ILocalPlayer, int> LocalPlayerRemoved { add => localPlayerRemoved.Add(value); remove => localPlayerRemoved.Remove(value); }

        /// <inheritdoc/>
        /// <remarks>
        /// Also returns false, and changes nothing, if <paramref name="player"/> is null, its
        /// <see cref="ILocalPlayer.Player"/> is null, or another local player already controls that
        /// player.
        /// </remarks>
        public bool TryAdd(ILocalPlayer player, out int localIndex)
        {
            localIndex = -1;
            if (player == null || player.Player == null) return false;
            if (TryGetLocalIndex(player, out _) || IsLocal(player.Player)) return false;

            for (int i = 0; i < Max; i++)
            {
                if (byIndex[i] != null) continue;
                byIndex[i] = player;
                ordered.Add(player);
                localIndex = i;
                localPlayerAdded.Invoke(player, i);
                return true;
            }
            return false;
        }

        public bool Remove(ILocalPlayer player)
        {
            if (!TryGetLocalIndex(player, out int index)) return false;
            byIndex[index] = null;
            ordered.Remove(player);
            localPlayerRemoved.Invoke(player, index);
            return true;
        }

        public bool TryGetLocalIndex(ILocalPlayer player, out int localIndex)
        {
            if (player != null)
            {
                for (int i = 0; i < Max; i++)
                {
                    if (!ReferenceEquals(byIndex[i], player)) continue;
                    localIndex = i;
                    return true;
                }
            }
            localIndex = -1;
            return false;
        }

        public bool TryGetLocalPlayer(IGamePlayer player, out ILocalPlayer localPlayer)
        {
            if (player != null)
            {
                for (int i = 0; i < Max; i++)
                {
                    var candidate = byIndex[i];
                    if (candidate == null || !ReferenceEquals(candidate.Player, player)) continue;
                    localPlayer = candidate;
                    return true;
                }
            }
            localPlayer = null;
            return false;
        }

        public bool IsLocal(IGamePlayer player) => TryGetLocalPlayer(player, out _);
    }
}
