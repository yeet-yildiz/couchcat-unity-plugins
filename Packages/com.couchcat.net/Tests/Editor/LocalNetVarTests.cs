using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace CouchCat.Net.Tests
{
    public class LocalNetVarTests
    {
        private LocalSession session;

        [SetUp]
        public void SetUp()
        {
            session = new LocalSession();
            session.StartLocal();
        }

        [TearDown]
        public void TearDown() => session.Leave(); // also resets Log.Side, which is static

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

        [Test]
        public void AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            var netVar = new LocalNetVar<int>(session, 1);
            (int, int) change = default;
            netVar.Changed += (_, __) => throw new System.InvalidOperationException("changed failed");
            netVar.Changed += (o, n) => change = (o, n);

            LogAssert.Expect(LogType.Exception, new Regex("changed failed"));
            netVar.Set(2);

            Assert.AreEqual((1, 2), change);
        }

        [Test]
        public void Set_AllocatesNothing()
        {
            var netVar = new LocalNetVar<int>(session, 1);
            int sum = 0;
            netVar.Changed += (o, n) => sum += n;
            netVar.Set(2); // the first call may compile code

            Assert.That(() => netVar.Set(3), Is.Not.AllocatingGCMemory());
            Assert.AreEqual(5, sum);
        }
    }
}
