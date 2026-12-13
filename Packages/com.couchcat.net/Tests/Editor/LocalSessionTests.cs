using System.Collections.Generic;
using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    public class LocalSessionTests
    {
        private LocalSession session;
        private List<string> log;

        [SetUp]
        public void SetUp()
        {
            session = new LocalSession();
            log = new List<string>();
            session.Started += () => log.Add($"started active={session.IsActive}");
            session.Stopped += () => log.Add($"stopped active={session.IsActive}");
            session.Disconnected += reason => log.Add("disconnected");
        }

        [Test]
        public void BeforeStarting_NothingIsActive()
        {
            Assert.IsFalse(session.IsActive);
            Assert.IsFalse(session.IsAuthority);
            Assert.IsFalse(session.IsNetworked);
        }

        [Test]
        public void StartLocal_StartsAsAuthority_WithoutNetwork()
        {
            session.StartLocal();

            CollectionAssert.AreEqual(new[] { "started active=True" }, log);
            Assert.IsTrue(session.IsAuthority);
            Assert.IsFalse(session.IsNetworked);
        }

        [Test]
        public void Leave_RaisesOnlyStopped()
        {
            session.StartLocal();
            session.Leave();

            CollectionAssert.AreEqual(new[] { "started active=True", "stopped active=False" }, log);
            Assert.IsFalse(session.IsAuthority);
        }

        [Test]
        public void Leave_WithoutASession_DoesNothing()
        {
            session.Leave();
            CollectionAssert.IsEmpty(log);
        }

        [Test]
        public void HostAndJoin_FailWithDisconnectedThenStopped()
        {
            string reason = null;
            session.Disconnected += r => reason = r;

            session.Host();
            session.Join("127.0.0.1");

            CollectionAssert.AreEqual(new[] { "disconnected", "stopped active=False", "disconnected", "stopped active=False" }, log);
            Assert.AreEqual(LocalSession.NoNetworkReason, reason);
            Assert.IsFalse(session.IsActive);
        }

        [Test]
        public void Starting_WhileRunning_LogsAnErrorAndDoesNothing()
        {
            session.StartLocal();

            LogAssert.Expect(LogType.Error, new Regex("already running"));
            session.StartLocal();
            LogAssert.Expect(LogType.Error, new Regex("already running"));
            session.Host();
            LogAssert.Expect(LogType.Error, new Regex("already running"));
            session.Join("x");

            CollectionAssert.AreEqual(new[] { "started active=True" }, log);
        }
    }

    public class LocalNetVarTests
    {
        private LocalSession session;

        [SetUp]
        public void SetUp()
        {
            session = new LocalSession();
            session.StartLocal();
        }

        [Test]
        public void Set_ChangesTheValue_AndRaisesChangedWithOldAndNew()
        {
            var netVar = new LocalNetVar<int>(session, 3);
            (int, int) change = default;
            netVar.Changed += (o, n) => change = (o, n);

            netVar.Set(5);

            Assert.AreEqual(5, netVar.Value);
            Assert.AreEqual((3, 5), change);
        }

        [Test]
        public void Set_ToTheSameValue_DoesNothing()
        {
            var netVar = new LocalNetVar<string>(session, "a");
            int changes = 0;
            netVar.Changed += (_, __) => changes++;

            netVar.Set("a");

            Assert.AreEqual(0, changes);
        }

        [Test]
        public void Set_IsAuthorityOnly()
        {
            var netVar = new LocalNetVar<int>(session, 1);
            session.Leave();

            LogAssert.Expect(LogType.Error, new Regex("only the authority"));
            netVar.Set(2);

            Assert.AreEqual(1, netVar.Value);
        }
    }

    public class LocalNetListTests
    {
        private LocalSession session;
        private LocalNetList<string> list;
        private List<string> log;

        [SetUp]
        public void SetUp()
        {
            session = new LocalSession();
            session.StartLocal();
            list = new LocalNetList<string>(session);
            log = new List<string>();
            list.Added += (i, item) => log.Add($"added {i} {item}");
            list.Removed += (i, item) => log.Add($"removed {i} {item}");
            list.Replaced += (i, o, n) => log.Add($"replaced {i} {o}->{n}");
            list.Cleared += () => log.Add("cleared");
        }

        [Test]
        public void Changes_RaiseEventsWithIndices()
        {
            list.Add("a");
            list.Add("c");
            list.Insert(1, "b");
            list.Set(0, "A");
            list.RemoveAt(2);

            CollectionAssert.AreEqual(new[] { "A", "b" }, list);
            Assert.AreEqual("b", list[1]);
            Assert.AreEqual(2, list.Count);

            list.Clear();

            CollectionAssert.AreEqual(new[]
            {
                "added 0 a", "added 1 c", "added 1 b", "replaced 0 a->A", "removed 2 c", "cleared",
            }, log);
            Assert.AreEqual(0, list.Count);
        }

        [Test]
        public void Changes_AreAuthorityOnly()
        {
            list.Add("a");
            session.Leave();
            log.Clear();

            LogAssert.Expect(LogType.Error, new Regex("Add: only the authority"));
            list.Add("b");
            LogAssert.Expect(LogType.Error, new Regex("Clear: only the authority"));
            list.Clear();

            CollectionAssert.AreEqual(new[] { "a" }, list);
            CollectionAssert.IsEmpty(log);
        }

        [Test]
        public void BadIndex_Throws()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => list.RemoveAt(0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => list.Set(0, "x"));
            CollectionAssert.IsEmpty(log);
        }
    }
}
