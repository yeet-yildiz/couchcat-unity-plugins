using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    public class LocalSpawnerPlayModeTests
    {
        private PlayModeWorld world;

        [SetUp]
        public void SetUp() => world = new PlayModeWorld();

        [TearDown]
        public void TearDown() => world.Dispose();

        [UnityTest]
        public IEnumerator ObjectDestroy_WithoutDespawn_StillRaisesDespawnedAndUnregisters()
        {
            var instance = world.Spawn();
            var despawned = new List<GameObject>();
            world.Spawner.Despawned += despawned.Add;

            Object.Destroy(instance);
            yield return null;

            CollectionAssert.AreEqual(new[] { instance }, despawned);
            Assert.AreEqual(0, world.Objects.Objects.Count);
        }

        [UnityTest]
        public IEnumerator Despawn_RaisesDespawnedOnce_EvenThoughOnDestroyRunsLater()
        {
            var instance = world.Spawn();
            int despawned = 0;
            world.Spawner.Despawned += _ => despawned++;

            world.Spawner.Despawn(instance);
            yield return null;

            Assert.IsTrue(instance == null, "destroyed");
            Assert.AreEqual(1, despawned);
            Assert.AreEqual(0, world.Objects.Objects.Count);
        }
    }
}
