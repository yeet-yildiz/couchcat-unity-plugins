using System;

namespace CouchCat.Net
{
    /// <summary>
    /// Scene changes that every machine follows. Replaces <c>NetworkManager.ServerChangeScene</c>.
    /// </summary>
    public interface ISceneFlow
    {
        /// <summary>Authority only. Every machine loads <paramref name="sceneName"/>.</summary>
        void LoadScene(string sceneName);

        /// <summary>Raised on every machine when a scene change begins.</summary>
        event Action<string> SceneLoadStarted;

        /// <summary>Raised on every machine once the scene is loaded and it is safe to spawn.</summary>
        event Action<string> SceneLoaded;
    }
}
