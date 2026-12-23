using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    public class PlayerRegistryTests
    {
        [Test]
        public void TryAdd_RegistersAndRaisesAdded()
        {
            var registry = new PlayerRegistry();
            var player = new FakePlayer(1);
            IGamePlayer added = null;
            registry.PlayerAdded += p => added = p;

            Assert.IsTrue(registry.TryAdd(player));

            Assert.AreSame(player, added);
            Assert.AreEqual(1, registry.Players.Count);
            Assert.IsTrue(registry.TryGet(player.Id, out var found));
            Assert.AreSame(player, found);
        }

        [Test]
        public void TryAdd_RejectsNullNoneAndDuplicateIds()
        {
            var registry = new PlayerRegistry();
            registry.TryAdd(new FakePlayer(1));
            int events = 0;
            registry.PlayerAdded += _ => events++;

            Assert.IsFalse(registry.TryAdd(null));
            Assert.IsFalse(registry.TryAdd(new FakePlayer(0)));
            Assert.IsFalse(registry.TryAdd(new FakePlayer(1)));
            Assert.AreEqual(0, events);
            Assert.AreEqual(1, registry.Players.Count);
        }

        [Test]
        public void Remove_UnregistersAndRaisesRemoved_OnlyForTheRegisteredInstance()
        {
            var registry = new PlayerRegistry();
            var player = new FakePlayer(1);
            registry.TryAdd(player);
            IGamePlayer removed = null;
            registry.PlayerRemoved += p => removed = p;

            Assert.IsFalse(registry.Remove(new FakePlayer(1)), "same id, different instance");
            Assert.IsTrue(registry.Remove(player));
            Assert.IsFalse(registry.Remove(player));

            Assert.AreSame(player, removed);
            Assert.AreEqual(0, registry.Players.Count);
            Assert.IsFalse(registry.TryGet(player.Id, out _));
        }

        [Test]
        public void Players_KeepsAddOrder_AndCannotBeCastBackAndModified()
        {
            var registry = new PlayerRegistry();
            var a = new FakePlayer(5);
            var b = new FakePlayer(2);
            registry.TryAdd(a);
            registry.TryAdd(b);

            CollectionAssert.AreEqual(new IGamePlayer[] { a, b }, (IEnumerable<IGamePlayer>)registry.Players);
            Assert.Throws<System.NotSupportedException>(() => ((IList<IGamePlayer>)registry.Players).Clear());
        }

        [Test]
        public void AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            var registry = new PlayerRegistry();
            var player = new FakePlayer(1);
            var log = new List<string>();
            registry.PlayerAdded += _ => throw new System.InvalidOperationException("added failed");
            registry.PlayerAdded += _ => log.Add("added");
            registry.PlayerRemoved += _ => throw new System.InvalidOperationException("removed failed");
            registry.PlayerRemoved += _ => log.Add("removed");

            LogAssert.Expect(LogType.Exception, new Regex("added failed"));
            Assert.IsTrue(registry.TryAdd(player));
            LogAssert.Expect(LogType.Exception, new Regex("removed failed"));
            Assert.IsTrue(registry.Remove(player));

            CollectionAssert.AreEqual(new[] { "added", "removed" }, log);
        }
    }

    public class LocalPlayerRegistryTests
    {
        private static FakeLocalPlayer NewLocal(int id) => new FakeLocalPlayer(new FakePlayer(id));

        [Test]
        public void TryAdd_GivesLowestFreeIndex_AndReusesFreedIndices()
        {
            var registry = new LocalPlayerRegistry();
            var a = NewLocal(1);
            var b = NewLocal(2);
            var c = NewLocal(3);

            Assert.IsTrue(registry.TryAdd(a, out int ia));
            Assert.IsTrue(registry.TryAdd(b, out int ib));
            Assert.AreEqual(0, ia);
            Assert.AreEqual(1, ib);

            registry.Remove(a);
            Assert.IsTrue(registry.TryAdd(c, out int ic));
            Assert.AreEqual(0, ic);
            CollectionAssert.AreEqual(new ILocalPlayer[] { b, c }, (IEnumerable<ILocalPlayer>)registry.LocalPlayers, "add order, not index order");
        }

        [Test]
        public void TryAdd_RejectsWhenFull()
        {
            var registry = new LocalPlayerRegistry();
            for (int i = 1; i <= LocalPlayerRegistry.Max; i++) Assert.IsTrue(registry.TryAdd(NewLocal(i), out _));

            Assert.IsFalse(registry.TryAdd(NewLocal(99), out int index));
            Assert.AreEqual(-1, index);
            Assert.AreEqual(4, registry.MaxLocalPlayers);
        }

        [Test]
        public void TryAdd_RejectsNullDuplicatesAndASecondLocalPlayerForTheSamePlayer()
        {
            var registry = new LocalPlayerRegistry();
            var local = NewLocal(1);
            registry.TryAdd(local, out _);

            Assert.IsFalse(registry.TryAdd(null, out _));
            Assert.IsFalse(registry.TryAdd(new FakeLocalPlayer(null), out _));
            Assert.IsFalse(registry.TryAdd(local, out _));
            Assert.IsFalse(registry.TryAdd(new FakeLocalPlayer(local.Player), out _));
            Assert.AreEqual(1, registry.LocalPlayers.Count);
        }

        [Test]
        public void Events_CarryTheLocalIndex()
        {
            var registry = new LocalPlayerRegistry();
            registry.TryAdd(NewLocal(1), out _);
            var second = NewLocal(2);
            var log = new List<string>();
            registry.LocalPlayerAdded += (p, i) => log.Add($"added {i}");
            registry.LocalPlayerRemoved += (p, i) => log.Add($"removed {i}");

            registry.TryAdd(second, out _);
            registry.Remove(second);

            CollectionAssert.AreEqual(new[] { "added 1", "removed 1" }, log);
        }

        [Test]
        public void Lookups_FindByLocalPlayerAndByPlayer()
        {
            var registry = new LocalPlayerRegistry();
            registry.TryAdd(NewLocal(1), out _);
            var local = NewLocal(2);
            registry.TryAdd(local, out _);
            var remote = new FakePlayer(3);

            Assert.IsTrue(registry.TryGetLocalIndex(local, out int index));
            Assert.AreEqual(1, index);
            Assert.IsTrue(registry.TryGetLocalPlayer(local.Player, out var found));
            Assert.AreSame(local, found);
            Assert.IsTrue(registry.IsLocal(local.Player));
            Assert.IsFalse(registry.IsLocal(remote));
            Assert.IsFalse(registry.IsLocal(null));
            Assert.IsFalse(registry.Remove(NewLocal(4)));
        }

        [Test]
        public void AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            var registry = new LocalPlayerRegistry();
            var player = NewLocal(1);
            var log = new List<string>();
            registry.LocalPlayerAdded += (_, __) => throw new System.InvalidOperationException("added failed");
            registry.LocalPlayerAdded += (_, i) => log.Add($"added {i}");
            registry.LocalPlayerRemoved += (_, __) => throw new System.InvalidOperationException("removed failed");
            registry.LocalPlayerRemoved += (_, i) => log.Add($"removed {i}");

            LogAssert.Expect(LogType.Exception, new Regex("added failed"));
            Assert.IsTrue(registry.TryAdd(player, out int index));
            Assert.AreEqual(0, index);
            LogAssert.Expect(LogType.Exception, new Regex("removed failed"));
            Assert.IsTrue(registry.Remove(player));

            CollectionAssert.AreEqual(new[] { "added 0", "removed 0" }, log);
        }
    }

    public class NetObjectRegistryTests
    {
        private sealed class Obj : INetObject
        {
            public Obj(uint id) => Id = new NetObjectId(id);
            public NetObjectId Id { get; }
            public GameObject GameObject => null;
            public PlayerId OwnerId => PlayerId.None;
            public bool IsOwnedLocally => false;
            public event System.Action<INetObject> OwnerChanged { add { } remove { } }
        }

        [Test]
        public void AddLookupRemove()
        {
            var registry = new NetObjectRegistry();
            var obj = new Obj(7);
            var log = new List<string>();
            registry.ObjectAdded += o => log.Add($"added {o.Id}");
            registry.ObjectRemoved += o => log.Add($"removed {o.Id}");

            Assert.IsTrue(registry.TryAdd(obj));
            Assert.IsFalse(registry.TryAdd(new Obj(7)));
            Assert.IsFalse(registry.TryAdd(new Obj(0)));
            Assert.IsTrue(registry.TryGet(obj.Id, out var found));
            Assert.AreSame(obj, found);
            Assert.IsFalse(registry.Remove(new Obj(7)));
            Assert.IsTrue(registry.Remove(obj));

            CollectionAssert.AreEqual(new[] { "added NetObject#7", "removed NetObject#7" }, log);
            Assert.AreEqual(0, registry.Objects.Count);
        }

        [Test]
        public void AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            var registry = new NetObjectRegistry();
            var obj = new Obj(7);
            var log = new List<string>();
            registry.ObjectAdded += _ => throw new System.InvalidOperationException("added failed");
            registry.ObjectAdded += _ => log.Add("added");
            registry.ObjectRemoved += _ => throw new System.InvalidOperationException("removed failed");
            registry.ObjectRemoved += _ => log.Add("removed");

            LogAssert.Expect(LogType.Exception, new Regex("added failed"));
            Assert.IsTrue(registry.TryAdd(obj));
            LogAssert.Expect(LogType.Exception, new Regex("removed failed"));
            Assert.IsTrue(registry.Remove(obj));

            CollectionAssert.AreEqual(new[] { "added", "removed" }, log);
        }
    }
}
