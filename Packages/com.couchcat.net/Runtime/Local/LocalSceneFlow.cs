using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="ISceneFlow"/> for couch play: loads a scene in single mode with
    /// <see cref="SceneManager.LoadSceneAsync(string, LoadSceneMode)"/>.
    /// </summary>
    /// <remarks>
    /// <para>The scene must be in the build settings. Only one load at a time: a
    /// <see cref="LoadScene"/> while another is in progress logs an error and does nothing.</para>
    /// <para>If the session is left while a scene loads, the load still finishes and
    /// <see cref="CurrentScene"/> names it, but <see cref="SceneLoaded"/> isn't raised: its handlers
    /// would set up a session that no longer exists. That holds even if a new session starts
    /// before the load finishes: the new session never gets <see cref="SceneLoaded"/> for it. A
    /// new session that may start mid-load should check <see cref="IsLoading"/>, and wait or call
    /// <see cref="LoadScene"/> again once it is false.</para>
    /// </remarks>
    public sealed class LocalSceneFlow : ISceneFlow, IDisposable
    {
        private readonly IGameSession session;
        private AsyncOperation loading;
        private int sessionsEnded;

        public LocalSceneFlow(IGameSession session)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            CurrentScene = SceneManager.GetActiveScene().name;
            session.Stopped += OnStopped;
        }

        public string CurrentScene { get; private set; }

        /// <summary>True from <see cref="LoadScene"/> until the load completes.</summary>
        public bool IsLoading => loading != null;

        public event Action<string> SceneLoadStarted;
        public event Action<string> SceneLoaded;

        public void LoadScene(string sceneName)
        {
            if (!session.IsAuthority)
            {
                Debug.LogError($"Didn't load scene {sceneName}: only the authority can change scenes.");
                return;
            }
            if (string.IsNullOrEmpty(sceneName))
            {
                Debug.LogError("Didn't load a scene: no scene name was given.");
                return;
            }
            if (loading != null)
            {
                Debug.LogError($"Didn't load scene {sceneName}: {CurrentScene} is still loading.");
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"Didn't load scene {sceneName}: it isn't in the build settings.");
                return;
            }

            var operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (operation == null)
            {
                Debug.LogError($"Didn't load scene {sceneName}: SceneManager refused to load it.");
                return;
            }

            int sessionAtStart = sessionsEnded;
            loading = operation;
            CurrentScene = sceneName;
            operation.completed += _ =>
            {
                loading = null;
                if (sessionsEnded == sessionAtStart) SafeEvents.Raise(SceneLoaded, sceneName);
            };
            SafeEvents.Raise(SceneLoadStarted, sceneName);
        }

        public void Dispose() => session.Stopped -= OnStopped;

        private void OnStopped() => sessionsEnded++;
    }
}
