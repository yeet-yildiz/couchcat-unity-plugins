using System.Collections.Generic;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// The prefabs <see cref="ISpawner"/> may spawn. One shared asset per game, so every machine
    /// knows the same prefabs (the Mirror implementation registers all of them at startup).
    /// </summary>
    [CreateAssetMenu(menuName = "CouchCat/Net/Spawnable Prefabs", fileName = "SpawnablePrefabs")]
    public sealed class SpawnablePrefabs : ScriptableObject
    {
        [SerializeField] private List<GameObject> prefabs = new List<GameObject>();

        /// <summary>Iterate with <c>for</c>, not <c>foreach</c>, to avoid allocating.</summary>
        public IReadOnlyList<GameObject> Prefabs => prefabs;

        public bool Contains(GameObject prefab) => prefab != null && prefabs.Contains(prefab);
    }
}
