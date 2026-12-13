using System;
using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="IGameSession"/> for couch play: this machine is the authority whenever a session
    /// is active, and there is no network.
    /// </summary>
    /// <remarks>
    /// <see cref="StartLocal"/> raises <see cref="Started"/> before it returns. <see cref="Host"/>
    /// and <see cref="Join"/> can't succeed here, so they end the way a failed start does:
    /// <see cref="Disconnected"/> with <see cref="NoNetworkReason"/>, then <see cref="Stopped"/>.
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

        public void StartLocal()
        {
            if (RejectIfRunning(nameof(StartLocal))) return;
            IsActive = true;
            Started?.Invoke();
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
            if (!IsActive) return;
            IsActive = false;
            Stopped?.Invoke();
        }

        private bool RejectIfRunning(string method)
        {
            if (!IsActive) return false;
            Debug.LogError($"{nameof(LocalSession)}.{method}: a session is already running. Call Leave() first.");
            return true;
        }

        private void FailToStart()
        {
            Disconnected?.Invoke(NoNetworkReason);
            Stopped?.Invoke();
        }
    }
}
