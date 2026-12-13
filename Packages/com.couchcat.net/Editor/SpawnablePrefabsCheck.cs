using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CouchCat.Net.Editor
{
    /// <summary>
    /// Finds spawnable prefabs without an <see cref="INetObject"/> on their root, which
    /// <see cref="ISpawner.Spawn"/> would reject at runtime. Runs when entering play mode (errors
    /// in the Console) and before every build (the build fails). The Inspector only warns when the
    /// list itself is edited, which misses a prefab that loses its component later.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class SpawnablePrefabsCheck : IPreprocessBuildWithReport
    {
        static SpawnablePrefabsCheck() => EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) => ThrowIfProblems(FindProblems(LoadAll()));

        /// <summary>One message per listed prefab without an <see cref="INetObject"/>, naming the list asset.</summary>
        internal static List<(SpawnablePrefabs asset, string message)> FindProblems(IEnumerable<SpawnablePrefabs> assets)
        {
            var problems = new List<(SpawnablePrefabs, string)>();
            foreach (var asset in assets)
            {
                if (asset == null) continue;
                var entries = asset.Entries;
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry != null && SpawnablePrefabs.LacksNetObject(entry))
                        problems.Add((asset, $"{asset.name}: entry {i} ({entry.name}) has no INetObject component on its root, so it can't be spawned."));
                }
            }
            return problems;
        }

        internal static void ThrowIfProblems(List<(SpawnablePrefabs asset, string message)> problems)
        {
            if (problems.Count == 0) return;
            var lines = new string[problems.Count];
            for (int i = 0; i < problems.Count; i++) lines[i] = problems[i].message;
            throw new BuildFailedException("Spawnable prefabs without INetObject:\n" + string.Join("\n", lines));
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode) return;
            foreach (var (asset, message) in FindProblems(LoadAll()))
                Debug.LogError(message, asset);
        }

        private static IEnumerable<SpawnablePrefabs> LoadAll()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(SpawnablePrefabs)))
                yield return AssetDatabase.LoadAssetAtPath<SpawnablePrefabs>(AssetDatabase.GUIDToAssetPath(guid));
        }
    }
}
