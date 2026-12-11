using System;

namespace CouchCat.Net
{
    /// <summary>
    /// The running game session: who has authority, and starting or leaving a game.
    /// Replaces <c>isServer</c>, <c>NetworkServer.active</c> and NetworkManager start/stop calls.
    /// </summary>
    /// <remarks>
    /// <para>Rule: gameplay checks <see cref="IsAuthority"/>, never <c>isServer</c>.
    /// Connections are never exposed: peers appear as players in <see cref="IReadOnlyPlayerRegistry"/>.</para>
    /// <para>Every start (<see cref="StartLocal"/>, <see cref="Host"/>, <see cref="Join"/>) ends in
    /// exactly one of:</para>
    /// <list type="bullet">
    /// <item><see cref="Started"/>: success.</item>
    /// <item><see cref="Disconnected"/> followed by <see cref="Stopped"/>: failure.</item>
    /// <item><see cref="Stopped"/> alone: cancelled with <see cref="Leave"/> before it started.</item>
    /// </list>
    /// <para>A "Connecting..." UI should close on <see cref="Started"/> or <see cref="Stopped"/>, which covers all three.</para>
    /// </remarks>
    public interface IGameSession
    {
        /// <summary>A session is running (after <see cref="Started"/>, before <see cref="Stopped"/>).</summary>
        bool IsActive { get; }

        /// <summary>
        /// This machine runs the game rules (host or server). True in local play while a session
        /// is active. False while no session is active.
        /// </summary>
        bool IsAuthority { get; }

        /// <summary>True when other machines can take part. False in pure couch play and while no session is active.</summary>
        bool IsNetworked { get; }

        /// <summary>Starts a session on this machine only, with no network. Logs an error and does nothing if one is already running or starting.</summary>
        void StartLocal();

        /// <summary>Starts a networked session with this machine as host (authority and client). Logs an error and does nothing if one is already running or starting.</summary>
        void Host();

        /// <summary>
        /// Joins a hosted session. Asynchronous: ends in <see cref="Started"/>, or, if the join
        /// fails (wrong address, timeout, refused), in <see cref="Disconnected"/> with the reason
        /// followed by <see cref="Stopped"/>. The address format depends on the transport (IP, lobby id...).
        /// </summary>
        void Join(string address);

        /// <summary>
        /// Leaves or stops the current session, or cancels a pending start; raises <see cref="Stopped"/>.
        /// Does nothing, and raises nothing, when no session is running or starting.
        /// </summary>
        void Leave();

        /// <summary>Raised once the session is running and players can be added.</summary>
        event Action Started;

        /// <summary>Raised whenever a session (or a pending start) ends, for any reason.</summary>
        event Action Stopped;

        /// <summary>
        /// Raised before <see cref="Stopped"/> when the session ended or failed to start without
        /// <see cref="Leave"/> being called (host left, connection lost, join failed), with a
        /// reason for the UI.
        /// </summary>
        event Action<string> Disconnected;
    }
}
