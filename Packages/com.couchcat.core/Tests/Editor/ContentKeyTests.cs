using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints; // AllocatingGCMemory() extension on Is.Not
using Is = UnityEngine.TestTools.Constraints.Is;

namespace CouchCat.Core.Tests
{
    // The expected hashes come from .NET's System.IO.Hashing.XxHash64, not from this code. Keys are
    // sent and saved, so if one of these fails, fix the code: never update the number.
    public class ContentKeyTests
    {
        [TestCase("a", 0xD24EC4F1A98C6E5BUL)]
        [TestCase("abc", 0x44BC2CF5AD770999UL)]
        [TestCase("heist", 0xB2A5DBB8AF0D760CUL)]
        [TestCase("item.key", 0x16FD311A0A235354UL)]
        [TestCase("item.crowbar", 0x5E3E65FFCD1ACB52UL)]
        [TestCase("Item.crowbar", 0x4B82C8C903EDD47FUL)]
        [TestCase("npc.guard.night", 0x787430627395AAC8UL)]
        [TestCase("item.crowbar.rusty.variant.blue1", 0x4F92CAF91A71E265UL)]
        [TestCase("Nobody inspects the spammish repetition", 0xFBCEA83C8A378BF1UL)]
        [TestCase("item.\u00e7anta", 0x5D6A4D1C3175518CUL)]
        [TestCase("item.cat.\U0001F63A", 0x9312BB23B83AEC7CUL)]
        public void FromId_MatchesTheGoldenHash(string id, ulong expected) =>
            Assert.AreEqual(expected, ContentKey.FromId(id).Value);

        [TestCase(256, 0x44EF5FA2931B9151UL)]
        [TestCase(257, 0x476064D7D5DEC02BUL)]
        [TestCase(300, 0x96F84D96B9CFCFC7UL)]
        public void FromId_TakesLongIds(int length, ulong expected) =>
            Assert.AreEqual(expected, ContentKey.FromId(new string('a', length)).Value);

        [Test]
        public void XxHash64_MatchesTheReference_ForEveryLengthUpTo101()
        {
            var data = new byte[101];
            for (int i = 0; i < data.Length; i++) data[i] = unchecked((byte)(i * 37 + 200));
            ulong all = 0;
            for (int length = 0; length <= data.Length; length++)
                all = unchecked(all * 31 + XxHash64.Compute(new ReadOnlySpan<byte>(data, 0, length)));

            Assert.AreEqual(0xF11A114DA9C555C8UL, all);
            Assert.AreEqual(0xEF46DB3751D8E999UL, XxHash64.Compute(default));
        }

        [Test]
        public void FromId_RejectsIdsThatCannotIdentifyAnything()
        {
            Assert.Throws<ArgumentException>(() => ContentKey.FromId(null));
            Assert.Throws<ArgumentException>(() => ContentKey.FromId(""));
            Assert.That(() => ContentKey.FromId("cut in half \ud83d"), Throws.InstanceOf<ArgumentException>());
        }

        [Test]
        public void Default_IsNone_AndInvalid()
        {
            Assert.AreEqual(ContentKey.None, default(ContentKey));
            Assert.IsFalse(ContentKey.None.IsValid);
            Assert.IsTrue(new ContentKey(1).IsValid);
        }

        [Test]
        public void Equality_ComparesValue()
        {
            var a = ContentKey.FromId("item.key");
            var b = new ContentKey(a.Value);
            var c = ContentKey.FromId("item.keys");

            Assert.IsTrue(a == b);
            Assert.IsFalse(a != b);
            Assert.IsTrue(a.Equals(b));
            Assert.IsTrue(a.Equals((object)b));
            Assert.IsFalse(a == c);
            Assert.IsTrue(a != c);
            Assert.IsFalse(a.Equals(c));
            Assert.IsFalse(a.Equals((object)c));
            Assert.IsFalse(a.Equals((object)a.Value));
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
            Assert.AreNotEqual(a.GetHashCode(), c.GetHashCode(), "equal hash codes would make every lookup slow");
        }

        [Test]
        public void ToString_IsReadable()
        {
            Assert.AreEqual("ContentKey#00000000000000FF", new ContentKey(255).ToString());
            Assert.AreEqual("ContentKey#None", ContentKey.None.ToString());
        }

        [Serializable]
        private class Holder
        {
            public ContentKey key;
            public int other;
        }

        [Test]
        public void UnityDoesNotSerializeIt() =>
            Assert.AreEqual("{\"other\":3}", JsonUtility.ToJson(new Holder { key = new ContentKey(7), other = 3 }));

        private sealed class Prices : IContentResolver<int>
        {
            private readonly Dictionary<ContentKey, int> prices = new Dictionary<ContentKey, int>();
            public Prices(ContentKey key, int price) => prices[key] = price;
            public bool TryResolve(ContentKey key, out int content) => prices.TryGetValue(key, out content);
        }

        [Test]
        public void HashingAndLookups_DoNotAllocate()
        {
            var key = ContentKey.FromId("item.key");
            string longId = new string('a', 256); // the README promises no allocation up to here
            IContentResolver<int> prices = new Prices(key, 5);
            bool found = false, foundNone = true;
            TestDelegate code = () =>
            {
                found = prices.TryResolve(ContentKey.FromId("item.key"), out _);
                foundNone = prices.TryResolve(ContentKey.None, out _);
                _ = ContentKey.FromId(longId);
                _ = key.Equals(ContentKey.None);
            };
            code(); // warm up: first calls can JIT or initialise statics

            Assert.That(code, Is.Not.AllocatingGCMemory());
            Assert.IsTrue(found);
            Assert.IsFalse(foundNone);
        }
    }
}
