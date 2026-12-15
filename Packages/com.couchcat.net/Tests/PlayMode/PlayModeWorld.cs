using System;
using CouchCat.Net.Local;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    /// <summary>A started local session with a spawner for one prefab, and no players.</summary>
    internal sealed class PlayModeWorld : IDisposable
    {
        public readonly LocalSession Session = new LocalSession();
        public readonly PlayerRegistry Players = new PlayerRegistry();
        public readonly LocalPlayerRegistry LocalPlayers = new LocalPlayerRegistry();
        public readonly NetObjectRegistry Objects = new NetObjectRegistry();
        public readonly GameObject Prefab;
        public readonly LocalSpawner Spawner;
        private readonly SpawnablePrefabs prefabs;

        public PlayModeWorld()
        {
            // An inactive template stands in for a prefab asset.
            Prefab = new GameObject("Door", typeof(NetObject));
            Prefab.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(Prefab);
            prefabs = ScriptableObject.CreateInstance<SpawnablePrefabs>();
            prefabs.SetPrefabs(new[] { Prefab });
            Spawner = new LocalSpawner(Session, prefabs, Objects, Players, LocalPlayers);
            Session.StartLocal();
        }

        public GameObject Spawn()
        {
            var instance = Spawner.Spawn(Prefab, Vector3.zero, Quaternion.identity);
            instance.SetActive(true);
            return instance;
        }

        public void Dispose()
        {
            Session.Leave();
            Spawner.Dispose();
            UnityEngine.Object.Destroy(Prefab);
            UnityEngine.Object.Destroy(prefabs);
        }
    }

    /// <summary>
    /// Adds an empty scene to the build settings for the tests that load one, and removes it
    /// afterwards. <see cref="LocalSceneFlow"/> only loads scenes in the build settings.
    /// </summary>
    /// <remarks>
    /// A run that crashes before <see cref="Cleanup"/> leaves the scene asset and its build
    /// settings entry in the project that ran the tests. The next run's <see cref="Setup"/>
    /// removes both first, so leftovers never pile up, and its <see cref="Cleanup"/> removes them.
    /// </remarks>
    public sealed class TestSceneInBuildSettings : IPrebuildSetup, IPostBuildCleanup
    {
        public const string Name = "CouchCatNetPlayModeTestScene";
        private const string Path = "Assets/" + Name + ".unity";

        public void Setup()
        {
#if UNITY_EDITOR
            Cleanup(); // leftovers from a crashed run
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            EditorSceneManager.SaveScene(scene, Path);
            EditorSceneManager.CloseScene(scene, true);
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes)
            {
                new EditorBuildSettingsScene(Path, true),
            };
            EditorBuildSettings.scenes = scenes.ToArray();
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.RemoveAll(s => s.path == Path) > 0) EditorBuildSettings.scenes = scenes.ToArray();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) != null) AssetDatabase.DeleteAsset(Path);
#endif
        }
    }
}
