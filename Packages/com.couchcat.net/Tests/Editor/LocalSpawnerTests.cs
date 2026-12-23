using System.Collections.Generic;
using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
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

            LogAssert.Expect(LogType.Error, new Regex("Foreign has no NetObject component on its root"));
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
        public void ThrowingDespawnedHandler_IsLogged_AndTheObjectIsStillUnregisteredAndDestroyed()
        {
            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            var later = new List<GameObject>();
            spawner.Despawned += _ => throw new System.InvalidOperationException("handler failed");
            spawner.Despawned += later.Add;

            LogAssert.Expect(LogType.Exception, new Regex("handler failed"));
            spawner.Despawn(instance);

            CollectionAssert.AreEqual(new[] { instance }, later, "later subscribers still run");
            Assert.AreEqual(0, objects.Objects.Count);
            Assert.IsTrue(instance == null, "destroyed");
        }

        [Test]
        public void ThrowingDespawnedHandler_DoesNotStopLeaveFromDespawningTheRest()
        {
            spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            spawner.Despawned += _ => throw new System.InvalidOperationException("handler failed");

            LogAssert.Expect(LogType.Exception, new Regex("handler failed"));
            LogAssert.Expect(LogType.Exception, new Regex("handler failed"));
            world.Session.Leave();

            Assert.AreEqual(0, objects.Objects.Count);
        }

        [Test]
        public void ThrowingSpawnedHandler_IsLogged_AndSpawnStillReturnsTheInstance()
        {
            spawner.Spawned += _ => throw new System.InvalidOperationException("handler failed");

            LogAssert.Expect(LogType.Exception, new Regex("handler failed"));
            var instance = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);

            Assert.IsNotNull(instance);
            Assert.AreEqual(1, objects.Objects.Count);
        }

        [Test]
        public void LeavingTheSession_DespawnsWhileStillTheAuthority()
        {
            var netVar = new LocalNetVar<int>(world.Session, 0);
            spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            bool authority = false;
            spawner.Despawned += _ =>
            {
                authority = world.Session.IsAuthority;
                netVar.Set(1); // would log "only the authority" after IsActive turned false
            };

            world.Session.Leave();

            Assert.IsTrue(authority);
            Assert.AreEqual(1, netVar.Value);
        }

        [Test]
        public void SpawningFromADespawnedHandlerDuringLeave_IsRejected()
        {
            spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            GameObject respawned = null;
            spawner.Despawned += _ => respawned = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);

            LogAssert.Expect(LogType.Error, new Regex("the session is ending"));
            world.Session.Leave();

            Assert.IsNull(respawned);
            Assert.AreEqual(0, objects.Objects.Count);
        }

        [Test]
        public void AStoppedHandlerThatStartsANewSession_KeepsWhatTheNewSessionSpawns()
        {
            spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            GameObject fresh = null;
            System.Action playAgain = null;
            playAgain = () =>
            {
                world.Session.Stopped -= playAgain;
                world.Session.StartLocal();
                fresh = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity);
            };
            world.Session.Stopped += playAgain;

            world.Session.Leave();

            Assert.IsTrue(world.Session.IsActive);
            Assert.IsNotNull(fresh, "the new session's object survives");
            Assert.AreEqual(1, objects.Objects.Count);
            Assert.AreSame(fresh, objects.Objects[0].GameObject);
        }

        [Test]
        public void NetObject_SetOwner_RaisesOwnerChanged_OnlyWhenTheOwnerChanges()
        {
            var owner = world.Player(1);
            var netObject = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity).GetComponent<NetObject>();
            var changes = new List<PlayerId>();
            netObject.OwnerChanged += o => changes.Add(o.OwnerId);

            netObject.SetOwner(owner.Id);
            netObject.SetOwner(owner.Id);
            Assert.IsTrue(netObject.IsOwnedLocally);
            netObject.SetOwner(PlayerId.None);

            CollectionAssert.AreEqual(new[] { owner.Id, PlayerId.None }, changes);
            Assert.IsFalse(netObject.IsOwnedLocally);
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

        [Test]
        public void OwnerChanged_AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            var netObject = spawner.Spawn(prefab, Vector3.zero, Quaternion.identity).GetComponent<NetObject>();
            var owner = PlayerId.None;
            netObject.OwnerChanged += _ => throw new System.InvalidOperationException("owner failed");
            netObject.OwnerChanged += o => owner = o.OwnerId;

            LogAssert.Expect(LogType.Exception, new Regex("owner failed"));
            netObject.SetOwner(world.Player(1).Id);

            Assert.AreEqual(world.Player(1).Id, owner);
        }
    }
}
