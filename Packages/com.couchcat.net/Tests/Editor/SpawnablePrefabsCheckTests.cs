using CouchCat.Net.EditorTools;
using NUnit.Framework;
using UnityEditor.Build;
using UnityEngine;

namespace CouchCat.Net.Tests
{
    public class SpawnablePrefabsCheckTests
    {
        private SpawnablePrefabs asset;
        private GameObject good;
        private GameObject plain;

        [SetUp]
        public void SetUp()
        {
            asset = ScriptableObject.CreateInstance<SpawnablePrefabs>();
            asset.name = "Prefabs";
            good = new GameObject("Good", typeof(NetObject));
            plain = new GameObject("Plain");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(asset);
            Object.DestroyImmediate(good);
            Object.DestroyImmediate(plain);
        }

        [Test]
        public void FindProblems_ReportsOnlyPrefabsWithoutNetObject()
        {
            asset.SetPrefabs(new[] { good, null, plain, good });

            var problems = SpawnablePrefabsCheck.FindProblems(new[] { asset, null });

            Assert.AreEqual(1, problems.Count);
            Assert.AreSame(asset, problems[0].asset);
            Assert.AreEqual("Prefabs: entry 2 (Plain) has no NetObject component on its root, so it can't be spawned.", problems[0].message);
        }

        [Test]
        public void FindProblems_ReportsAnotherINetObject_SinceSpawnersNeedNetObject()
        {
            var foreign = new GameObject("Foreign", typeof(FakeNetObject));
            try
            {
                asset.SetPrefabs(new[] { foreign });
                var problems = SpawnablePrefabsCheck.FindProblems(new[] { asset });
                Assert.AreEqual(1, problems.Count);
                StringAssert.Contains("entry 0 (Foreign) has no NetObject", problems[0].message);
            }
            finally
            {
                Object.DestroyImmediate(foreign);
            }
        }

        [Test]
        public void ThrowIfProblems_FailsTheBuild()
        {
            asset.SetPrefabs(new[] { plain });
            var problems = SpawnablePrefabsCheck.FindProblems(new[] { asset });

            var e = Assert.Throws<BuildFailedException>(() => SpawnablePrefabsCheck.ThrowIfProblems(problems));
            StringAssert.Contains("entry 0 (Plain)", e.Message);
        }

        [Test]
        public void ThrowIfProblems_CleanList_DoesNotThrow()
        {
            asset.SetPrefabs(new[] { good });
            Assert.DoesNotThrow(() => SpawnablePrefabsCheck.ThrowIfProblems(SpawnablePrefabsCheck.FindProblems(new[] { asset })));
        }
    }
}
