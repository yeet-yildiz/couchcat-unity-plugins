using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
}
