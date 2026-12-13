using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using CouchCat.Net.Editor;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    public class LocalSpawnerTests
    {
        private LocalWorld world;
        private NetObjectRegistry objects;
        private SpawnablePrefabs prefabs;
        private GameObject prefab;
        private GameObject unlisted;
        private GameObject foreignNetObject;
        private LocalSpawner spawner;
        private readonly List<Object> toDestroy = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            world = new LocalWorld(localPlayerCount: 1);
            objects = new NetObjectRegistry();
            prefab = Track(new GameObject("Door", typeof(NetObject)));
            unlisted = Track(new GameObject("Unlisted", typeof(NetObject)));
            foreignNetObject = Track(new GameObject("Foreign", typeof(FakeNetObject)));
            prefabs = Track(ScriptableObject.CreateInstance<SpawnablePrefabs>());
            prefabs.SetPrefabs(new[] { prefab, foreignNetObject });
            spawner = new LocalSpawner(world.Session, prefabs, objects, world.Players, world.LocalPlayers);
        }

        [TearDown]
        public void TearDown()
        {
            spawner.Dispose();
            world.Dispose();
            foreach (var obj in objects.Objects) toDestroy.Add(obj.GameObject);
            foreach (var obj in toDestroy) if (obj != null) Object.DestroyImmediate(obj);
            toDestroy.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            toDestroy.Add(obj);
            return obj;
        }

        [Test]
        public void Spawn_RegistersWithANewId_AndRaisesSpawned()
        {
            GameObject spawnedEvent = null;
            spawner.Spawned += go => spawnedEvent = go;

            var a = spawner.Spawn(prefab, new Vector3(1, 2, 3), Quaternion.identity);
            var b = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);

            Assert.AreSame(b, spawnedEvent);
            Assert.AreEqual(new Vector3(1, 2, 3), a.transform.position);
            var idA = a.GetComponent<NetObject>().Id;
            var idB = b.GetComponent<NetObject>().Id;
            Assert.IsTrue(idA.IsValid);
            Assert.AreNotEqual(idA, idB);
            Assert.IsTrue(objects.TryGet(idA, out var found));
            Assert.AreSame(a, found.GameObject);
        }

        [Test]
        public void Spawn_SetupRunsBeforeTheIdIsAssigned_AsWithMirror()
        {
            NetObjectId idDuringSetup = new NetObjectId(123);
            int registeredDuringSetup = -1;

            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity, setup: go =>
            {
                idDuringSetup = go.GetComponent<NetObject>().Id;
                registeredDuringSetup = objects.Objects.Count;
            });

            Assert.AreEqual(NetObjectId.None, idDuringSetup);
            Assert.AreEqual(0, registeredDuringSetup);
            Assert.IsTrue(instance.GetComponent<NetObject>().Id.IsValid);
        }

        [Test]
        public void Spawn_SetupThatThrows_DestroysTheInstance()
        {
            LogAssert.Expect(LogType.Exception, new Regex("setup failed"));
            LogAssert.Expect(LogType.Error, new Regex("setup callback for Door threw"));

            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity,
                                         setup: _ => throw new System.InvalidOperationException("setup failed"));

            Assert.IsNull(instance);
            Assert.AreEqual(0, objects.Objects.Count);
        }

        [Test]
        public void Spawn_Owner_IsSetAndOwnedLocally()
        {
            var owner = world.Player(1);
            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity, owner.Id);
            var netObject = instance.GetComponent<NetObject>();

            Assert.AreEqual(owner.Id, netObject.OwnerId);
            Assert.IsTrue(netObject.IsOwnedLocally);

            var authorityOwned = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            Assert.IsFalse(authorityOwned.GetComponent<NetObject>().IsOwnedLocally);
        }

        [Test]
        public void Spawn_Rejections_LogAndReturnNull()
        {
            LogAssert.Expect(LogType.Error, new Regex("prefab is null"));
            Assert.IsNull(spawner.Spawn(null, Vector3.zero, Quaternion.identity));

            LogAssert.Expect(LogType.Error, new Regex("Unlisted isn't listed"));
            Assert.IsNull(spawner.Spawn(unlisted, Vector3.zero, Quaternion.identity));

            LogAssert.Expect(LogType.Error, new Regex("Foreign implements INetObject with its own component"));
            Assert.IsNull(spawner.Spawn(foreignNetObject, Vector3.zero, Quaternion.identity));

            LogAssert.Expect(LogType.Error, new Regex("owner Player#9 isn't a registered player"));
            Assert.IsNull(spawner.Spawn(prefab, Vector3.zero, Quaternion.identity, new PlayerId(9)));

            world.Session.Leave();
            LogAssert.Expect(LogType.Error, new Regex("only the authority can spawn"));
            Assert.IsNull(spawner.Spawn(prefab, Vector3.zero, Quaternion.identity));

            Assert.AreEqual(0, objects.Objects.Count);
        }

        [Test]
        public void Despawn_RaisesDespawnedWhileRegistered_ThenUnregistersAndDestroys()
        {
            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            var id = instance.GetComponent<NetObject>().Id;
            bool registeredDuringEvent = false;
            spawner.Despawned += go => registeredDuringEvent = objects.TryGet(id, out _);

            spawner.Despawn(instance);

            Assert.IsTrue(registeredDuringEvent);
            Assert.IsFalse(objects.TryGet(id, out _));
            Assert.IsTrue(instance == null, "destroyed");
        }

        [Test]
        public void Despawn_Rejections_LogAndDoNothing()
        {
            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            var stranger = Track(new GameObject("Stranger"));

            LogAssert.Expect(LogType.Error, new Regex("Stranger: it wasn't spawned by this spawner"));
            spawner.Despawn(stranger);
            LogAssert.Expect(LogType.Error, new Regex("null: it wasn't spawned"));
            spawner.Despawn(null);

            world.Session.Leave(); // despawns everything
            var late = instance;
            LogAssert.Expect(LogType.Error, new Regex("only the authority can despawn"));
            spawner.Despawn(late);
        }

        [Test]
        public void LeavingTheSession_DespawnsEverything()
        {
            var a = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            var b = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            var despawned = new List<GameObject>();
            spawner.Despawned += despawned.Add;

            world.Session.Leave();

            CollectionAssert.AreEquivalent(new[] { a, b }, despawned);
            Assert.AreEqual(0, objects.Objects.Count);
        }

        [Test]
        public void DestroyingWithoutDespawn_StillRaisesDespawnedAndUnregisters()
        {
            var instance = Track(spawner.Spawn(prefab, Vector3.zero, Quaternion.identity));
            var netObject = instance.GetComponent<NetObject>();
            GameObject despawned = null;
            spawner.Despawned += go => despawned = go;

            // Edit mode doesn't call OnDestroy on DestroyImmediate, so invoke what it would run.
            typeof(NetObject).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(netObject, null);

            Assert.AreSame(instance, despawned);
            Assert.AreEqual(0, objects.Objects.Count);
        }

        [Test]
        public void MessageSentAfterSpawn_ResolvesTheNewObject()
        {
            bool resolved = false;
            world.Messaging.Subscribe((in Ping m, IGamePlayer target) => resolved = objects.TryGet(new NetObjectId((uint)m.Value), out _));

            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            world.Messaging.SendToAll(new Ping((int)instance.GetComponent<NetObject>().Id.Value));
            world.Messaging.Dispatch();

            Assert.IsTrue(resolved);
        }
    }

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
            Assert.AreEqual("Prefabs: entry 2 (Plain) has no INetObject component on its root, so it can't be spawned.", problems[0].message);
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
