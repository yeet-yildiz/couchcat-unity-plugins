using System;
using CouchCat.Core;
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
        private readonly LocalSession session;
        private readonly SafeEvent<string> sceneLoadStarted = new SafeEvent<string>();
        private readonly SafeEvent<string> sceneLoaded = new SafeEvent<string>();
        private AsyncOperation loading;
        private bool disposed;

        public LocalSceneFlow(LocalSession session)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            CurrentScene = SceneManager.GetActiveScene().name;
        }

        public string CurrentScene { get; private set; }

        /// <summary>True from <see cref="LoadScene"/> until the load completes.</summary>
        public bool IsLoading => loading != null;

        public event Action<string> SceneLoadStarted { add => sceneLoadStarted.Add(value); remove => sceneLoadStarted.Remove(value); }
        public event Action<string> SceneLoaded { add => sceneLoaded.Add(value); remove => sceneLoaded.Remove(value); }

        public void LoadScene(string sceneName)
        {
            if (!session.IsAuthority)
            {
                Log.Error(NetLog.Tag, $"Didn't load scene {sceneName}: only the authority can change scenes.");
                return;
            }
            if (string.IsNullOrEmpty(sceneName))
            {
                Log.Error(NetLog.Tag, "Didn't load a scene: no scene name was given.");
                return;
            }
            if (loading != null)
            {
                Log.Error(NetLog.Tag, $"Didn't load scene {sceneName}: {CurrentScene} is still loading.");
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Log.Error(NetLog.Tag, $"Didn't load scene {sceneName}: it isn't in the build settings.");
                return;
            }

            var operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (operation == null)
            {
                Log.Error(NetLog.Tag, $"Didn't load scene {sceneName}: SceneManager refused to load it.");
                return;
            }

            var teardown = session.Teardown; // this session's: a new session has another one
            loading = operation;
            CurrentScene = sceneName;
            operation.completed += _ =>
            {
                loading = null;
                if (!teardown.HasStarted && !disposed) sceneLoaded.Invoke(sceneName);
            };
            sceneLoadStarted.Invoke(sceneName);
        }

        /// <summary>Stops raising <see cref="SceneLoaded"/>. A load in progress still finishes, without it.</summary>
        public void Dispose() => disposed = true;
    }
}
