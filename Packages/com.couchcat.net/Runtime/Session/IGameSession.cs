using System;

namespace CouchCat.Net
{
    /// <summary>
    /// The running game session: who has authority, and starting or leaving a game.
    /// Replaces <c>isServer</c>, <c>NetworkServer.active</c> and NetworkManager start/stop calls.
    /// </summary>
    /// <remarks>
    /// Rule: gameplay checks <see cref="IsAuthority"/>, never <c>isServer</c>.
    /// Connections are never exposed: peers appear as players in <see cref="IPlayerRegistry"/>.
    /// </remarks>
    public interface IGameSession
    {
        /// <summary>A session is running.</summary>
        bool IsActive { get; }

        /// <summary>This machine runs the game rules (host or server). Always true in local play.</summary>
        bool IsAuthority { get; }

        /// <summary>False in pure couch play, true when other machines can take part.</summary>
        bool IsNetworked { get; }

        /// <summary>Starts a session on this machine only, with no network.</summary>
        void StartLocal();

        /// <summary>Starts a networked session with this machine as host (authority and client).</summary>
        void Host();

        /// <summary>Joins a hosted session. The address format depends on the transport (IP, lobby id...).</summary>
        void Join(string address);

        /// <summary>Leaves or stops the current session. Safe to call when none is running.</summary>
        void Leave();

        /// <summary>Raised once the session is running and players can be added.</summary>
        event Action Started;

        /// <summary>Raised whenever the session ends, for any reason.</summary>
        event Action Stopped;

        /// <summary>
        /// Raised before <see cref="Stopped"/> when the session ended unexpectedly
        /// (host left, connection lost), with a reason for the UI.
        /// </summary>
        event Action<string> Disconnected;
    }
}
