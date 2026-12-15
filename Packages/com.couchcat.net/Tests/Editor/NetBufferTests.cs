using System;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;

namespace CouchCat.Net.Tests
{
    public class NetBufferTests
    {
        private NetBufferWriter writer;
        private NetBufferReader reader;

        [SetUp]
        public void SetUp()
        {
            writer = new NetBufferWriter();
            reader = new NetBufferReader();
        }

        private NetBufferReader ReadBack()
        {
            reader.Reset(writer.Written);
            return reader;
        }

        [Test]
        public void EveryType_RoundTrips()
        {
            var guid = Guid.NewGuid();
            writer.WriteBool(true);
            writer.WriteByte(200);
            writer.WriteSByte(-100);
            writer.WriteShort(-30000);
            writer.WriteUShort(60000);
            writer.WriteInt(int.MinValue);
            writer.WriteUInt(uint.MaxValue);
            writer.WriteLong(long.MinValue);
            writer.WriteULong(ulong.MaxValue);
            writer.WriteFloat(-1.5f);
            writer.WriteDouble(Math.PI);
            writer.WriteString("héllo 😺");
            writer.WriteString(null);
            writer.WriteString("");
            writer.WriteBytes(new ArraySegment<byte>(new byte[] { 9, 8, 7, 6 }, 1, 2));
            writer.WriteBytes(default);
            writer.WriteGuid(guid);
            writer.WriteVector2(new Vector2(1, 2));
            writer.WriteVector3(new Vector3(1, 2, 3));
            writer.WriteVector2Int(new Vector2Int(-1, 2));
            writer.WriteVector3Int(new Vector3Int(-1, 2, -3));
            writer.WriteQuaternion(new Quaternion(0.1f, 0.2f, 0.3f, 0.9f));
            writer.WriteColor32(new Color32(1, 2, 3, 4));
            writer.WritePlayerId(new PlayerId(42));
            writer.WriteNetObjectId(new NetObjectId(4_000_000_000));

            var r = ReadBack();
            Assert.AreEqual(true, r.ReadBool());
            Assert.AreEqual(200, r.ReadByte());
            Assert.AreEqual(-100, r.ReadSByte());
            Assert.AreEqual(-30000, r.ReadShort());
            Assert.AreEqual(60000, r.ReadUShort());
            Assert.AreEqual(int.MinValue, r.ReadInt());
            Assert.AreEqual(uint.MaxValue, r.ReadUInt());
            Assert.AreEqual(long.MinValue, r.ReadLong());
            Assert.AreEqual(ulong.MaxValue, r.ReadULong());
            Assert.AreEqual(-1.5f, r.ReadFloat());
            Assert.AreEqual(Math.PI, r.ReadDouble());
            Assert.AreEqual("héllo 😺", r.ReadString(16));
            Assert.IsNull(r.ReadString(16));
            Assert.AreEqual("", r.ReadString(0));
            CollectionAssert.AreEqual(new byte[] { 8, 7 }, r.ReadBytes(2));
            CollectionAssert.IsEmpty(r.ReadBytes(0));
            Assert.AreEqual(guid, r.ReadGuid());
            Assert.AreEqual(new Vector2(1, 2), r.ReadVector2());
            Assert.AreEqual(new Vector3(1, 2, 3), r.ReadVector3());
            Assert.AreEqual(new Vector2Int(-1, 2), r.ReadVector2Int());
            Assert.AreEqual(new Vector3Int(-1, 2, -3), r.ReadVector3Int());
            var q = r.ReadQuaternion();
            Assert.AreEqual((0.1f, 0.2f, 0.3f, 0.9f), (q.x, q.y, q.z, q.w));
            Assert.AreEqual(new Color32(1, 2, 3, 4), r.ReadColor32());
            Assert.AreEqual(new PlayerId(42), r.ReadPlayerId());
            Assert.AreEqual(new NetObjectId(4_000_000_000), r.ReadNetObjectId());
            Assert.AreEqual(0, r.Remaining);
        }

        [Test]
        public void Writer_RefusesNonFiniteValues_AndWritesNothingForThem()
        {
            Assert.Throws<NetWriteException>(() => writer.WriteFloat(float.NaN));
            Assert.Throws<NetWriteException>(() => writer.WriteDouble(double.PositiveInfinity));
            Assert.Throws<NetWriteException>(() => writer.WriteVector2(new Vector2(1, float.NaN)));
            Assert.Throws<NetWriteException>(() => writer.WriteVector3(new Vector3(1, 2, float.NegativeInfinity)));
            Assert.Throws<NetWriteException>(() => writer.WriteQuaternion(new Quaternion(0, 0, 0, float.NaN)));
            Assert.AreEqual(0, writer.Written.Count);
        }

        [Test]
        public void Writer_RefusesALoneSurrogate_AndWritesNothingForIt()
        {
            Assert.Throws<NetWriteException>(() => writer.WriteString("a\uD83D"));
            Assert.Throws<NetWriteException>(() => writer.WriteString("\uDE3A"));
            Assert.AreEqual(0, writer.Written.Count);
        }

        [Test]
        public void Reader_RejectsNonFiniteValues()
        {
            writer.WriteInt(BitConverter.SingleToInt32Bits(float.NaN));
            Assert.Throws<NetReadException>(() => ReadBack().ReadFloat());

            writer.Reset();
            writer.WriteLong(BitConverter.DoubleToInt64Bits(double.NegativeInfinity));
            Assert.Throws<NetReadException>(() => ReadBack().ReadDouble());

            writer.Reset();
            writer.WriteFloat(1);
            writer.WriteFloat(2);
            writer.WriteInt(BitConverter.SingleToInt32Bits(float.PositiveInfinity));
            Assert.Throws<NetReadException>(() => ReadBack().ReadVector3());
        }

        [Test]
        public void Reader_ThrowsOnTruncatedData()
        {
            writer.WriteShort(1);
            Assert.Throws<NetReadException>(() => ReadBack().ReadInt());
        }

        [Test]
        public void Reader_ThrowsOnMalformedBool()
        {
            writer.WriteByte(2);
            Assert.Throws<NetReadException>(() => ReadBack().ReadBool());
        }

        [Test]
        public void ReadString_CountsCharacters_AndRejectsLongerStrings()
        {
            writer.WriteString("abcd");
            Assert.AreEqual("abcd", ReadBack().ReadString(4));
            Assert.Throws<NetReadException>(() => ReadBack().ReadString(3));
        }

        [Test]
        public void ReadString_RejectsAHugeLengthBeforeAllocating()
        {
            writer.WriteInt(int.MaxValue); // claims 2 GB follow
            Assert.Throws<NetReadException>(() => ReadBack().ReadString(100));
        }

        [Test]
        public void ReadString_RejectsNegativeLengthAndInvalidUtf8()
        {
            writer.WriteInt(-2);
            Assert.Throws<NetReadException>(() => ReadBack().ReadString(10));

            writer.Reset();
            writer.WriteInt(1);
            writer.WriteByte(0xFF);
            Assert.Throws<NetReadException>(() => ReadBack().ReadString(10));
        }

        [Test]
        public void ReadBytes_RejectsOverLimitAndNegativeLengths()
        {
            writer.WriteBytes(new ArraySegment<byte>(new byte[5]));
            Assert.Throws<NetReadException>(() => ReadBack().ReadBytes(4));

            writer.Reset();
            writer.WriteInt(-1);
            Assert.Throws<NetReadException>(() => ReadBack().ReadBytes(4));
        }

        [Test]
        public void Writer_GrowsPastItsInitialBuffer()
        {
            var big = new byte[10_000];
            big[9_999] = 1;
            writer.WriteBytes(new ArraySegment<byte>(big));
            Assert.AreEqual(1, ReadBack().ReadBytes(10_000)[9_999]);
        }
    }
}
