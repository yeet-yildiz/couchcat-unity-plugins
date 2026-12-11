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
            EqualityComparer<PlayerId>.Default.Equals(a, b); // warm up static comparer

            Assert.That(() =>
            {
                _ = a == b;
                _ = a.Equals(b);
                _ = EqualityComparer<PlayerId>.Default.Equals(a, b);
                map.TryGetValue(b, out _);
            }, Is.Not.AllocatingGCMemory());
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
        public void LargeValues_HashWithoutOverflowError()
        {
            Assert.DoesNotThrow(() => new NetObjectId(uint.MaxValue).GetHashCode());
        }

        [Test]
        public void EqualityAndDictionaryLookup_DoNotAllocate()
        {
            var a = new NetObjectId(1);
            var b = new NetObjectId(2);
            var map = new Dictionary<NetObjectId, int> { [a] = 10, [b] = 20 };
            EqualityComparer<NetObjectId>.Default.Equals(a, b);

            Assert.That(() =>
            {
                _ = a == b;
                _ = a.Equals(b);
                map.TryGetValue(b, out _);
            }, Is.Not.AllocatingGCMemory());
        }
    }
}
