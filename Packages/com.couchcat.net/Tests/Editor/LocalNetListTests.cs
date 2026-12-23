using System.Collections.Generic;
using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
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

        [TearDown]
        public void TearDown() => session.Leave(); // also resets Log.Side, which is static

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

        [Test]
        public void AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            var list = new LocalNetList<string>(session);
            var log = new List<string>();
            list.Added += (_, __) => throw new System.InvalidOperationException("added failed");
            list.Added += (i, item) => log.Add($"added {i} {item}");
            list.Replaced += (_, __, ___) => throw new System.InvalidOperationException("replaced failed");
            list.Replaced += (i, old, item) => log.Add($"replaced {i} {old} {item}");
            list.Removed += (_, __) => throw new System.InvalidOperationException("removed failed");
            list.Removed += (i, item) => log.Add($"removed {i} {item}");
            list.Cleared += () => throw new System.InvalidOperationException("cleared failed");
            list.Cleared += () => log.Add("cleared");

            LogAssert.Expect(LogType.Exception, new Regex("added failed"));
            list.Add("a");
            LogAssert.Expect(LogType.Exception, new Regex("added failed"));
            list.Insert(0, "b");
            LogAssert.Expect(LogType.Exception, new Regex("replaced failed"));
            list.Set(1, "c");
            LogAssert.Expect(LogType.Exception, new Regex("removed failed"));
            list.RemoveAt(0);
            LogAssert.Expect(LogType.Exception, new Regex("cleared failed"));
            list.Clear();

            CollectionAssert.AreEqual(new[] { "added 0 a", "added 0 b", "replaced 1 a c", "removed 0 b", "cleared" }, log);
        }
    }
}
