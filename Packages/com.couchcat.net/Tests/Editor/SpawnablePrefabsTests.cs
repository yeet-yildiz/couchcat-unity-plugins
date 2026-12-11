using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace CouchCat.Net.Tests
{
    public class SpawnablePrefabsTests
    {
        private SpawnablePrefabs asset;
        private GameObject listed;
        private GameObject other;

        [SetUp]
        public void SetUp()
        {
            asset = ScriptableObject.CreateInstance<SpawnablePrefabs>();
            listed = new GameObject("Listed", typeof(FakeNetObject));
            other = new GameObject("Other", typeof(FakeNetObject));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(asset);
            Object.DestroyImmediate(listed);
            Object.DestroyImmediate(other);
        }

        [Test]
        public void Contains_ListedPrefab_IsTrue()
        {
            asset.SetPrefabs(new[] { listed });
            Assert.IsTrue(asset.Contains(listed));
        }

        [Test]
        public void Contains_UnlistedPrefab_IsFalse()
        {
            asset.SetPrefabs(new[] { listed });
            Assert.IsFalse(asset.Contains(other));
        }

        [Test]
        public void Contains_Null_IsFalse_EvenWithEmptyEntries()
        {
            asset.SetPrefabs(new GameObject[] { null, listed });
            Assert.IsFalse(asset.Contains(null));
        }

        [Test]
        public void Prefabs_SkipsEmptyAndDuplicateEntries()
        {
            asset.SetPrefabs(new[] { listed, null, listed, other });
            CollectionAssert.AreEqual(new[] { listed, other }, (IEnumerable<GameObject>)asset.Prefabs);
        }

        [Test]
        public void Prefabs_CannotBeCastBackAndModified()
        {
            asset.SetPrefabs(new[] { listed });
            Assert.IsNotInstanceOf<List<GameObject>>(asset.Prefabs);
            Assert.Throws<System.NotSupportedException>(() => ((IList<GameObject>)asset.Prefabs).Add(other));
        }

        [Test]
        public void ChangingTheList_AfterReading_UpdatesContainsAndPrefabs()
        {
            asset.SetPrefabs(new[] { listed });
            Assert.IsFalse(asset.Contains(other));                 // builds the cache
            Assert.AreEqual(1, asset.Prefabs.Count);

            asset.SetPrefabs(new[] { listed, other });

            Assert.IsTrue(asset.Contains(other));
            CollectionAssert.AreEqual(new[] { listed, other }, (IEnumerable<GameObject>)asset.Prefabs);
        }

        [Test]
        public void FindProblems_ReportsEmptyAndDuplicateEntries()
        {
            var problems = SpawnablePrefabs.FindProblems(new[] { listed, null, listed });
            CollectionAssert.AreEqual(new[] { "Entry 1 is empty.", "Entry 2 (Listed) is listed twice." }, problems);
        }

        [Test]
        public void FindProblems_ReportsPrefabWithoutNetObject()
        {
            var plain = new GameObject("Plain");
            try
            {
                var problems = SpawnablePrefabs.FindProblems(new[] { listed, plain });
                CollectionAssert.AreEqual(
                    new[] { "Entry 1 (Plain) has no INetObject component on its root, so it can't be spawned." },
                    problems);
            }
            finally
            {
                Object.DestroyImmediate(plain);
            }
        }

        [Test]
        public void FindProblems_CleanList_IsEmpty()
        {
            CollectionAssert.IsEmpty(SpawnablePrefabs.FindProblems(new[] { listed, other }));
        }
    }
}
