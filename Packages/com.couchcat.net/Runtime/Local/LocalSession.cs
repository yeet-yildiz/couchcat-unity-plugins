using System;
using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="IGameSession"/> for couch play: this machine is the authority whenever a session
    /// is active, and there is no network.
    /// </summary>
    /// <remarks>
    /// <para><see cref="StartLocal"/> raises <see cref="Started"/> before it returns.</para>
    /// <para><see cref="Host"/> and <see cref="Join"/> can't succeed here, so they end the way a
    /// failed start does: <see cref="Disconnected"/> with <see cref="NoNetworkReason"/>, then
    /// <see cref="Stopped"/>. Both are raised before the call returns, so a "Connecting..." panel
    /// must be opened, and these events subscribed, before calling <see cref="Join"/>.</para>
    /// <para><see cref="Leave"/> first despawns every spawned object while this machine is still
    /// the authority, so <see cref="ISpawner.Despawned"/> handlers can still change state. Then it
    /// drops every queued intent and message, and only then raises <see cref="Stopped"/>. That
    /// cleanup doesn't depend on who subscribed first, so a <see cref="Stopped"/> handler can start
    /// a new session ("Play again") without the old session's cleanup touching it.</para>
    /// <para>A subscriber that throws is logged, and the other subscribers still run.</para>
    /// </remarks>
    public sealed class LocalSession : IGameSession
    {
        /// <summary>The <see cref="Disconnected"/> reason for <see cref="Host"/> and <see cref="Join"/>.</summary>
        public const string NoNetworkReason = "Online play isn't available: this is the local (couch play) implementation.";

        public bool IsActive { get; private set; }
        public bool IsAuthority => IsActive;
        public bool IsNetworked => false;

        public event Action Started;
        public event Action Stopped;
        public event Action<string> Disconnected;

        /// <summary>
        /// True while <see cref="Ending"/> runs. The session is still active, but nothing new may be
        /// spawned into it.
        /// </summary>
        internal bool IsEnding { get; private set; }

        /// <summary>Raised by <see cref="Leave"/> while still the authority. The spawner despawns everything here.</summary>
        internal event Action Ending;

        /// <summary>
        /// Raised by <see cref="Leave"/> after <see cref="IsActive"/> turned false and before
        /// <see cref="Stopped"/>. Messaging drops its queue here.
        /// </summary>
        internal event Action Ended;

        public void StartLocal()
        {
            if (RejectIfRunning(nameof(StartLocal))) return;
            IsActive = true;
            SafeEvents.Raise(Started);
        }

        public void Host()
        {
            if (RejectIfRunning(nameof(Host))) return;
            FailToStart();
        }

        public void Join(string address)
        {
            if (RejectIfRunning(nameof(Join))) return;
            FailToStart();
        }

        public void Leave()
        {
            if (!IsActive || IsEnding) return;
            IsEnding = true;
            SafeEvents.Raise(Ending);
            IsEnding = false;
            IsActive = false;
            SafeEvents.Raise(Ended);
            SafeEvents.Raise(Stopped);
        }

        private bool RejectIfRunning(string method)
        {
            if (!IsActive) return false;
            Debug.LogError($"{nameof(LocalSession)}.{method}: a session is already running. Call Leave() first.");
            return true;
        }

        private void FailToStart()
        {
            SafeEvents.Raise(Disconnected, NoNetworkReason);
            SafeEvents.Raise(Stopped);
        }
    }
}
