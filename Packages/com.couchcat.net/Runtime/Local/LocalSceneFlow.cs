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
    /// The scene must be in the build settings. Only one load at a time: a <see cref="LoadScene"/>
    /// while another is in progress logs an error and does nothing.
    /// </remarks>
    public sealed class LocalSceneFlow : ISceneFlow
    {
        private readonly IGameSession session;
        private AsyncOperation loading;

        public LocalSceneFlow(IGameSession session)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            CurrentScene = SceneManager.GetActiveScene().name;
        }

        public string CurrentScene { get; private set; }

        public event Action<string> SceneLoadStarted;
        public event Action<string> SceneLoaded;

        public void LoadScene(string sceneName)
        {
            if (!session.IsAuthority)
            {
                Debug.LogError($"Didn't load scene {sceneName}: only the authority can change scenes.");
                return;
            }
            if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"Didn't load scene '{sceneName}': it isn't in the build settings.");
                return;
            }
            if (loading != null)
            {
                Debug.LogError($"Didn't load scene {sceneName}: {CurrentScene} is still loading.");
                return;
            }

            CurrentScene = sceneName;
            loading = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            loading.completed += _ =>
            {
                loading = null;
                SceneLoaded?.Invoke(sceneName);
            };
            SceneLoadStarted?.Invoke(sceneName);
        }
    }
}
