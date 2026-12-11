using System;

namespace CouchCat.Net
{
    /// <summary>
    /// Scene changes that every machine follows. Replaces <c>NetworkManager.ServerChangeScene</c>.
    /// </summary>
    public interface ISceneFlow
    {
        /// <summary>
        /// The scene every machine is in or loading. Read it when you start, because
        /// <see cref="SceneLoaded"/> is not replayed. Players who join later load this scene.
        /// </summary>
        string CurrentScene { get; }

        /// <summary>Authority only: on other machines it logs an error and does nothing. Every machine loads <paramref name="sceneName"/>.</summary>
        void LoadScene(string sceneName);

        /// <summary>Raised on every machine when a scene change begins.</summary>
        event Action<string> SceneLoadStarted;

        /// <summary>Raised on every machine once the scene is loaded and it is safe to spawn.</summary>
        event Action<string> SceneLoaded;
    }
}
