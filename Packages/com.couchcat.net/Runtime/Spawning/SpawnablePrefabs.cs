using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// The prefabs <see cref="ISpawner"/> may spawn. One shared asset per game, so every machine
    /// knows the same prefabs (the Mirror implementation registers all of them at startup).
    /// </summary>
    /// <remarks>
    /// Empty and duplicate entries are ignored. They, and prefabs without a <see cref="NetObject"/>
    /// component on their root (which <see cref="ISpawner.Spawn"/> would reject), are reported as
    /// warnings in the Inspector. Prefabs without a <see cref="NetObject"/> are also reported as
    /// errors when entering play mode, and fail the build. Those two checks cover every
    /// <see cref="SpawnablePrefabs"/> asset in the project, not only the ones a build uses, so
    /// keep every list valid.
    /// </remarks>
    [CreateAssetMenu(menuName = "CouchCat/Net/Spawnable Prefabs", fileName = "SpawnablePrefabs")]
    public sealed class SpawnablePrefabs : ScriptableObject
    {
        [SerializeField] private List<GameObject> prefabs = new List<GameObject>();

        private ReadOnlyCollection<GameObject> valid;
        private HashSet<GameObject> lookup;

        /// <summary>
        /// The listed prefabs, without empty or duplicate entries. Read-only: it can't be cast
        /// back to a list and modified. Iterate with <c>for</c>, not <c>foreach</c>, to avoid allocating.
        /// </summary>
        public IReadOnlyList<GameObject> Prefabs
        {
            get
            {
                Build();
                return valid;
            }
        }

        /// <summary>True if <paramref name="prefab"/> is listed. Constant time.</summary>
        public bool Contains(GameObject prefab)
        {
            if (prefab == null) return false;
            Build();
            return lookup.Contains(prefab);
        }

        /// <summary>
        /// Messages for empty entries, duplicates, and prefabs without a <see cref="NetObject"/> on
        /// their root, in list order. Empty when the list is clean.
        /// </summary>
        internal static List<string> FindProblems(IReadOnlyList<GameObject> entries)
        {
            var problems = new List<string>();
            var seen = new HashSet<GameObject>();
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry == null) problems.Add($"Entry {i} is empty.");
                else if (!seen.Add(entry)) problems.Add($"Entry {i} ({entry.name}) is listed twice.");
                else if (LacksNetObject(entry))
                    problems.Add($"Entry {i} ({entry.name}) has no {nameof(NetObject)} component on its root, so it can't be spawned.");
            }
            return problems;
        }

        /// <summary>
        /// True for a prefab that <see cref="ISpawner.Spawn"/> would reject: no <see cref="NetObject"/>
        /// on its root. Another <see cref="INetObject"/> implementation doesn't count, because
        /// spawners assign ids and owners through <see cref="NetObject"/>.
        /// </summary>
        internal static bool LacksNetObject(GameObject prefab) => !prefab.TryGetComponent(out NetObject _);

        /// <summary>The list as serialized, with empty and duplicate entries.</summary>
        internal IReadOnlyList<GameObject> Entries => prefabs;

        internal void SetPrefabs(IEnumerable<GameObject> entries)
        {
            prefabs = new List<GameObject>(entries);
            Invalidate();
        }

        private void Build()
        {
            if (lookup != null) return;
            lookup = new HashSet<GameObject>();
            var list = new List<GameObject>();
            for (int i = 0; i < prefabs.Count; i++)
            {
                var entry = prefabs[i];
                if (entry != null && lookup.Add(entry)) list.Add(entry);
            }
            valid = list.AsReadOnly();
        }

        private void Invalidate()
        {
            lookup = null;
            valid = null;
        }

        private void OnEnable() => Invalidate();

        private void OnValidate()
        {
            Invalidate();
            var problems = FindProblems(prefabs);
            for (int i = 0; i < problems.Count; i++)
                Debug.LogWarning($"{name}: {problems[i]}", this);
        }
    }
}
