using System;
using CouchCat.Core;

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
    /// <para>While a session is active, core's <see cref="Log.Side"/> is <c>LOCAL</c>. It is set before
    /// <see cref="Started"/> and reset before <see cref="Stopped"/>.</para>
    /// </remarks>
    public sealed class LocalSession : IGameSession
    {
        /// <summary>The <see cref="Disconnected"/> reason for <see cref="Host"/> and <see cref="Join"/>.</summary>
        public const string NoNetworkReason = "Online play isn't available: this is the local (couch play) implementation.";

        private const string LogSide = "LOCAL";

        private readonly SafeEvent started = new SafeEvent();
        private readonly SafeEvent stopped = new SafeEvent();
        private readonly SafeEvent<string> disconnected = new SafeEvent<string>();
        private readonly SafeEvent ending = new SafeEvent();
        private readonly SafeEvent ended = new SafeEvent();
        private int generation;

        public bool IsActive { get; private set; }
        public bool IsAuthority => IsActive;
        public bool IsNetworked => false;

        public event Action Started { add => started.Add(value); remove => started.Remove(value); }
        public event Action Stopped { add => stopped.Add(value); remove => stopped.Remove(value); }
        public event Action<string> Disconnected { add => disconnected.Add(value); remove => disconnected.Remove(value); }

        /// <summary>
        /// The cleanup of the current session, or of the last one while none is active. Null before the
        /// first. Every session has its own, so work that outlives its session can tell by it.
        /// </summary>
        internal Teardown Teardown { get; private set; }

        /// <summary>True while <see cref="Teardown"/> runs. The session is still active, but nothing new may be spawned into it.</summary>
        internal bool IsEnding => IsActive && Teardown.HasStarted;

        /// <summary>A step of every session's <see cref="Teardown"/>. The spawner despawns everything here.</summary>
        internal event Action Ending { add => ending.Add(value); remove => ending.Remove(value); }

        /// <summary>
        /// The last step of every session's <see cref="Teardown"/>, after <see cref="Ending"/>, whose
        /// handlers can still send. Messaging drops its queue here.
        /// </summary>
        internal event Action Ended { add => ended.Add(value); remove => ended.Remove(value); }

        public void StartLocal()
        {
            if (RejectIfRunning(nameof(StartLocal))) return;
            IsActive = true;
            Log.Side = LogSide;
            Teardown = new Teardown(++generation);
            Teardown.Add(RunOn.Always, ended.Invoke); // steps run in reverse order: added first, so it runs last
            Teardown.Add(RunOn.Always, ending.Invoke);
            started.Invoke();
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
            Teardown.Run(TeardownReason.Ended);
            IsActive = false;
            Log.Side = null;
            stopped.Invoke();
        }

        private bool RejectIfRunning(string method)
        {
            if (!IsActive) return false;
            Log.Error(NetLog.Tag, $"{nameof(LocalSession)}.{method}: a session is already running. Call Leave() first.");
            return true;
        }

        private void FailToStart()
        {
            disconnected.Invoke(NoNetworkReason);
            stopped.Invoke();
        }
    }
}
