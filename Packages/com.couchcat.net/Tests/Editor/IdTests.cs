using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints; // AllocatingGCMemory() extension on Is.Not
using Is = UnityEngine.TestTools.Constraints.Is;

namespace CouchCat.Net.Tests
{
    public class PlayerIdTests
    {
        [Test]
        public void Default_IsNone_AndInvalid()
        {
            Assert.AreEqual(PlayerId.None, default(PlayerId));
            Assert.IsFalse(PlayerId.None.IsValid);
            Assert.IsTrue(new PlayerId(1).IsValid);
        }

        [Test]
        public void Equality_ComparesValue()
        {
            var a = new PlayerId(3);
            var b = new PlayerId(3);
            var c = new PlayerId(4);

            Assert.IsTrue(a == b);
            Assert.IsFalse(a != b);
            Assert.IsTrue(a.Equals(b));
            Assert.IsTrue(a.Equals((object)b));
            Assert.IsFalse(a == c);
            Assert.IsFalse(a.Equals((object)3));
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        }

        [Test]
        public void ToString_IsReadable()
        {
            Assert.AreEqual("Player#7", new PlayerId(7).ToString());
            Assert.AreEqual("Player#None", PlayerId.None.ToString());
        }

        [Test]
        public void EqualityAndDictionaryLookup_DoNotAllocate()
        {
            var a = new PlayerId(1);
            var b = new PlayerId(2);
            var map = new Dictionary<PlayerId, int> { [a] = 10, [b] = 20 };
            TestDelegate code = () =>
            {
                _ = a == b;
                _ = a.Equals(b);
                _ = EqualityComparer<PlayerId>.Default.Equals(a, b);
                map.TryGetValue(b, out _);
            };
            code(); // warm up: first calls can JIT or initialise statics

            Assert.That(code, Is.Not.AllocatingGCMemory());
        }
    }

    public class NetObjectIdTests
    {
        [Test]
        public void Default_IsNone_AndInvalid()
        {
            Assert.AreEqual(NetObjectId.None, default(NetObjectId));
            Assert.IsFalse(NetObjectId.None.IsValid);
            Assert.IsTrue(new NetObjectId(1).IsValid);
        }

        [Test]
        public void Equality_ComparesValue()
        {
            var a = new NetObjectId(9);
            var b = new NetObjectId(9);
            var c = new NetObjectId(10);

            Assert.IsTrue(a == b);
            Assert.IsTrue(a.Equals((object)b));
            Assert.IsFalse(a == c);
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        }

        [Test]
        public void ToString_IsReadable()
        {
            Assert.AreEqual("NetObject#12", new NetObjectId(12).ToString());
            Assert.AreEqual("NetObject#None", NetObjectId.None.ToString());
        }

        // GetHashCode uses an explicit unchecked cast, so it can't throw even when a project
        // compiles with -checked+. A checked { } block here wouldn't test that: checked is
        // lexical and doesn't reach into GetHashCode. So assert the wrapped value instead.
        [Test]
        public void HashCode_WrapsValuesAboveIntMax()
        {
            Assert.AreEqual(-1, new NetObjectId(uint.MaxValue).GetHashCode());
            Assert.AreEqual(int.MinValue, new NetObjectId(0x8000_0000u).GetHashCode());
        }

        [Test]
        public void EqualityAndDictionaryLookup_DoNotAllocate()
        {
            var a = new NetObjectId(1);
            var b = new NetObjectId(2);
            var map = new Dictionary<NetObjectId, int> { [a] = 10, [b] = 20 };
            TestDelegate code = () =>
            {
                _ = a == b;
                _ = a.Equals(b);
                map.TryGetValue(b, out _);
            };
            code();

            Assert.That(code, Is.Not.AllocatingGCMemory());
        }
    }
}
