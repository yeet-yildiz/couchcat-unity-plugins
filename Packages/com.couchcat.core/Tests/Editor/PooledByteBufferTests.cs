using System;
using System.Buffers;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints; // AllocatingGCMemory() extension on Is.Not
using Is = UnityEngine.TestTools.Constraints.Is;

namespace CouchCat.Core.Tests
{
    public class PooledByteBufferTests
    {
        private PooledByteBuffer buffer;

        [SetUp]
        public void SetUp() => buffer = new PooledByteBuffer();

        [TearDown]
        public void TearDown() => buffer.Dispose();

        private static readonly Guid SomeGuid = new Guid("00112233-4455-6677-8899-aabbccddeeff");

        private static void WriteEverything(IByteWriter w)
        {
            w.WriteBool(true);
            w.WriteBool(false);
            w.WriteByte(200);
            w.WriteSByte(-100);
            w.WriteShort(-30000);
            w.WriteUShort(60000);
            w.WriteInt(int.MinValue + 1);
            w.WriteUInt(uint.MaxValue - 1);
            w.WriteLong(long.MinValue + 1);
            w.WriteULong(ulong.MaxValue - 1);
            w.WriteFloat(-1.5f);
            w.WriteDouble(0.1);
            w.WriteString("h\u00e9\U0001F63A");
            w.WriteString(null);
            w.WriteString("");
            w.WriteBytes(new ArraySegment<byte>(new byte[] { 9, 8, 7, 6 }, 1, 2));
            w.WriteBytes(default);
            w.WriteGuid(SomeGuid);
            w.WriteVector2(new Vector2(1, 2));
            w.WriteVector3(new Vector3(1, 2, 3));
            w.WriteVector4(new Vector4(1, 2, 3, 4));
            w.WriteVector2Int(new Vector2Int(-1, 2));
            w.WriteVector3Int(new Vector3Int(-1, 2, -3));
            w.WriteQuaternion(new Quaternion(4, 3, 2, 1));
            w.WriteColor32(new Color32(1, 2, 3, 4));
        }

        // Saves and other machines depend on these bytes. If this fails, fix the code: never update the text.
        private const string Everything =
            "01 00 C8 9C D08A 60EA 01000080 FEFFFFFF 0100000000000080 FEFFFFFFFFFFFFFF 0000C0BF 9A9999999999B93F " +
            "07000000 68C3A9F09F98BA FFFFFFFF 00000000 02000000 0807 00000000 33221100554477668899AABBCCDDEEFF " +
            "0000803F 00000040 0000803F 00000040 00004040 0000803F 00000040 00004040 00008040 " +
            "FFFFFFFF 02000000 FFFFFFFF 02000000 FDFFFFFF 00008040 00004040 00000040 0000803F 01020304";

        [Test]
        public void TheFormat_NeverChanges()
        {
            WriteEverything(buffer);
            Assert.AreEqual(Everything.Replace(" ", ""), BitConverter.ToString(buffer.Written.ToArray()).Replace("-", ""));
        }

        [Test]
        public void EveryType_RoundTrips()
        {
            WriteEverything(buffer);
            IByteReader r = buffer;
            Assert.AreEqual(true, r.ReadBool());
            Assert.AreEqual(false, r.ReadBool());
            Assert.AreEqual(200, r.ReadByte());
            Assert.AreEqual(-100, r.ReadSByte());
            Assert.AreEqual(-30000, r.ReadShort());
            Assert.AreEqual(60000, r.ReadUShort());
            Assert.AreEqual(int.MinValue + 1, r.ReadInt());
            Assert.AreEqual(uint.MaxValue - 1, r.ReadUInt());
            Assert.AreEqual(long.MinValue + 1, r.ReadLong());
            Assert.AreEqual(ulong.MaxValue - 1, r.ReadULong());
            Assert.AreEqual(-1.5f, r.ReadFloat());
            Assert.AreEqual(0.1, r.ReadDouble());
            Assert.AreEqual("h\u00e9\U0001F63A", r.ReadString(4));
            Assert.IsNull(r.ReadString(0));
            Assert.AreEqual("", r.ReadString(0));
            CollectionAssert.AreEqual(new byte[] { 8, 7 }, r.ReadBytes(2));
            CollectionAssert.IsEmpty(r.ReadBytes(0));
            Assert.AreEqual(SomeGuid, r.ReadGuid());
            Assert.AreEqual(new Vector2(1, 2), r.ReadVector2());
            Assert.AreEqual(new Vector3(1, 2, 3), r.ReadVector3());
            var v = r.ReadVector4();
            Assert.AreEqual((1f, 2f, 3f, 4f), (v.x, v.y, v.z, v.w));
            Assert.AreEqual(new Vector2Int(-1, 2), r.ReadVector2Int());
            Assert.AreEqual(new Vector3Int(-1, 2, -3), r.ReadVector3Int());
            var q = r.ReadQuaternion();
            Assert.AreEqual((4f, 3f, 2f, 1f), (q.x, q.y, q.z, q.w));
            Assert.AreEqual(new Color32(1, 2, 3, 4), r.ReadColor32());
            Assert.AreEqual(0, buffer.Remaining);
        }

        [Test]
        public void ReadingTruncatedData_AlwaysThrows_WhereverItIsCut()
        {
            Action<IByteReader>[] reads =
            {
                r => r.ReadBool(), r => r.ReadByte(), r => r.ReadSByte(), r => r.ReadShort(), r => r.ReadUShort(),
                r => r.ReadInt(), r => r.ReadUInt(), r => r.ReadLong(), r => r.ReadULong(), r => r.ReadFloat(),
                r => r.ReadDouble(), r => r.ReadGuid(), r => r.ReadVector2(), r => r.ReadVector3(), r => r.ReadVector4(),
                r => r.ReadVector2Int(), r => r.ReadVector3Int(), r => r.ReadQuaternion(), r => r.ReadColor32(),
            };
            int[] sizes = { 1, 1, 1, 2, 2, 4, 4, 8, 8, 4, 8, 16, 8, 12, 16, 8, 12, 16, 4 };
            for (int i = 0; i < reads.Length; i++)
            {
                for (int size = 0; size < sizes[i]; size++)
                {
                    buffer.Load(new byte[size]);
                    Assert.Throws<ByteReadException>(() => reads[i](buffer), $"read {i} of {size} bytes");
                }
                buffer.Load(new byte[sizes[i]]);
                Assert.DoesNotThrow(() => reads[i](buffer), $"read {i}");
                Assert.AreEqual(0, buffer.Remaining, $"read {i}");
            }
        }

        private static readonly float[] NonFinite = { float.NaN, float.PositiveInfinity, float.NegativeInfinity };

        [Test]
        public void NonFiniteValues_AreNotWritten_WhicheverComponentHasThem()
        {
            foreach (float bad in NonFinite)
            {
                Assert.Throws<ByteWriteException>(() => buffer.WriteFloat(bad));
                Assert.Throws<ByteWriteException>(() => buffer.WriteDouble(bad));
                for (int i = 0; i < 4; i++)
                {
                    var v = Vector4.one;
                    v[i] = bad;
                    if (i < 2) Assert.Throws<ByteWriteException>(() => buffer.WriteVector2(new Vector2(v.x, v.y)));
                    if (i < 3) Assert.Throws<ByteWriteException>(() => buffer.WriteVector3(new Vector3(v.x, v.y, v.z)));
                    Assert.Throws<ByteWriteException>(() => buffer.WriteVector4(v));
                    Assert.Throws<ByteWriteException>(() => buffer.WriteQuaternion(new Quaternion(v.x, v.y, v.z, v.w)));
                }
            }
            Assert.AreEqual(0, buffer.Written.Count);
        }

        [Test]
        public void NonFiniteValues_AreNotRead_WhicheverComponentHasThem()
        {
            foreach (float bad in NonFinite)
            {
                buffer.Reset();
                buffer.WriteLong(BitConverter.DoubleToInt64Bits(bad));
                Assert.Throws<ByteReadException>(() => buffer.ReadDouble());
                for (int i = 0; i < 4; i++)
                {
                    buffer.Reset();
                    for (int j = 0; j < 4; j++) buffer.WriteInt(BitConverter.SingleToInt32Bits(i == j ? bad : 1f));
                    var data = buffer.Written.ToArray();
                    void Refuses(Action read)
                    {
                        buffer.Load(data);
                        Assert.Throws<ByteReadException>(() => read());
                    }
                    if (i < 1) Refuses(() => buffer.ReadFloat());
                    if (i < 2) Refuses(() => buffer.ReadVector2());
                    if (i < 3) Refuses(() => buffer.ReadVector3());
                    Refuses(() => buffer.ReadVector4());
                    Refuses(() => buffer.ReadQuaternion());
                }
            }
        }

        [Test]
        public void ALoneSurrogate_IsNotWritten()
        {
            Assert.Throws<ByteWriteException>(() => buffer.WriteString("a\uD83D"));
            Assert.AreEqual(0, buffer.Written.Count);
        }

        [Test]
        public void Doubles_BeyondTheRangeOfAFloat_RoundTrip()
        {
            buffer.WriteDouble(double.MaxValue);
            buffer.WriteDouble(double.MinValue);
            Assert.AreEqual(double.MaxValue, buffer.ReadDouble());
            Assert.AreEqual(double.MinValue, buffer.ReadDouble());
        }

        [Test]
        public void ReadBool_AcceptsOnlyZeroAndOne()
        {
            buffer.WriteByte(2);
            Assert.Throws<ByteReadException>(() => buffer.ReadBool());
        }

        [TestCase("abc", 3)]
        [TestCase("\u20ac\u20ac", 2)] // 3 bytes per character, the most there is
        [TestCase("\U0001F63A", 2)]
        public void ReadString_AllowsExactlyTheLimit(string value, int length)
        {
            buffer.WriteString(value);
            var data = buffer.Written.ToArray();
            Assert.AreEqual(value, buffer.ReadString(length));
            buffer.Load(data);
            Assert.Throws<ByteReadException>(() => buffer.ReadString(length - 1));
        }

        [Test]
        public void ReadString_AllowsAnyLimit()
        {
            foreach (int limit in new[] { 1_000_000_000, int.MaxValue }) // three times either overflows an int
            {
                buffer.Reset();
                buffer.WriteString("a");
                Assert.AreEqual("a", buffer.ReadString(limit));
            }
        }

        [Test]
        public void ReadString_RejectsBadLengthsAndInvalidUtf8()
        {
            foreach (int count in new[] { -2, int.MinValue, int.MaxValue, 4 })
            {
                buffer.Reset();
                buffer.WriteInt(count);
                buffer.WriteByte((byte)'a');
                Assert.Throws<ByteReadException>(() => buffer.ReadString(count == int.MaxValue ? 100 : int.MaxValue), $"length {count}");
            }
            buffer.Reset();
            buffer.WriteBytes(new ArraySegment<byte>(new byte[] { 0xC3 }));
            Assert.Throws<ByteReadException>(() => buffer.ReadString(10));
        }

        [Test]
        public void ReadString_ChecksTheClaimedSizeBeforeTheData()
        {
            buffer.WriteInt(301);
            var e = Assert.Throws<ByteReadException>(() => buffer.ReadString(100));
            StringAssert.Contains("can't fit in 100 characters", e.Message);
        }

        [Test]
        public void ReadBytes_RejectsBadLengths()
        {
            buffer.WriteBytes(new ArraySegment<byte>(new byte[5]));
            var data = buffer.Written.ToArray();
            Assert.AreEqual(5, buffer.ReadBytes(5).Length);
            buffer.Load(data);
            Assert.Throws<ByteReadException>(() => buffer.ReadBytes(4));

            foreach (int count in new[] { -1, int.MinValue, int.MaxValue })
            {
                buffer.Reset();
                buffer.WriteInt(count);
                Assert.Throws<ByteReadException>(() => buffer.ReadBytes(int.MaxValue), $"length {count}");
            }
        }

        [Test]
        public void ANegativeLimit_IsTheCallersMistake_NotBadData()
        {
            buffer.WriteString("a");
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.ReadString(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.ReadBytes(-1));
        }

        private sealed class OwnReadException : Exception { }
        private sealed class OwnWriteException : Exception { }

        private sealed class OwnErrorsBuffer : PooledByteBuffer
        {
            protected override Exception CreateReadError(string message) => new OwnReadException();
            protected override Exception CreateWriteError(string message) => new OwnWriteException();
        }

        [Test]
        public void ADerivedBuffer_ThrowsItsOwnExceptions()
        {
            using var own = new OwnErrorsBuffer();
            Assert.Throws<OwnWriteException>(() => own.WriteFloat(float.NaN));
            Assert.Throws<OwnWriteException>(() => own.WriteDouble(double.NaN));
            Assert.Throws<OwnWriteException>(() => own.WriteVector3(new Vector3(0, float.NaN, 0)));
            Assert.Throws<OwnWriteException>(() => own.WriteString("\uDE3A"));

            void Refuses(Action read, params byte[] data)
            {
                own.Load(data);
                Assert.Throws<OwnReadException>(() => read());
            }
            Refuses(() => own.ReadByte());
            Refuses(() => own.ReadBool(), 2);
            Refuses(() => own.ReadFloat(), 0, 0, 0x80, 0x7F);
            Refuses(() => own.ReadDouble(), 0, 0, 0, 0, 0, 0, 0xF0, 0x7F);
            Refuses(() => own.ReadString(9), 0xFE, 0xFF, 0xFF, 0xFF);          // negative length
            Refuses(() => own.ReadString(0), 1, 0, 0, 0, (byte)'a');           // too many bytes
            Refuses(() => own.ReadString(1), 2, 0, 0, 0, (byte)'a', (byte)'a'); // too many characters
            Refuses(() => own.ReadString(9), 1, 0, 0, 0, 0xFF);                // invalid UTF-8
            Refuses(() => own.ReadBytes(9), 0xFF, 0xFF, 0xFF, 0xFF);
            Refuses(() => own.ReadBytes(0), 1, 0, 0, 0, 7);
        }

        /// <summary>Pooled memory isn't cleared, so what an earlier test left there could hide a lost byte.</summary>
        private static void FillThePoolWithJunk()
        {
            for (int size = 256; size <= 1 << 18; size *= 2)
            {
                var junk = ArrayPool<byte>.Shared.Rent(size);
                junk.AsSpan().Fill(0x55);
                ArrayPool<byte>.Shared.Return(junk);
            }
        }

        [Test]
        public void ItGrows_AndKeepsWhatWasWritten()
        {
            FillThePoolWithJunk();
            for (int i = 1; i <= 5000; i++) buffer.WriteInt(-i); // every int ends in 0xFF, so a lost byte shows
            buffer.WriteBytes(new ArraySegment<byte>(Enumerable.Repeat((byte)7, 100_000).ToArray()));
            Assert.AreEqual(5000 * 4 + 4 + 100_000, buffer.Written.Count);
            for (int i = 1; i <= 5000; i++) Assert.AreEqual(-i, buffer.ReadInt());
            Assert.IsTrue(buffer.ReadBytes(100_000).All(b => b == 7));
        }

        [Test]
        public void ItGrows_AfterAPartialRead_AndWrittenStillHasEverything()
        {
            FillThePoolWithJunk();
            buffer.WriteInt(-1);
            buffer.WriteInt(-2);
            Assert.AreEqual(-1, buffer.ReadInt());
            Assert.AreEqual(8, buffer.Written.Count);
            buffer.WriteBytes(new ArraySegment<byte>(new byte[1000]));
            Assert.AreEqual(8 + 4 + 1000, buffer.Written.Count);
            Assert.AreEqual(-1, BitConverter.ToInt32(buffer.Written.Array, 0));
            Assert.AreEqual(-2, buffer.ReadInt());
        }

        [Test]
        public void ItGrows_InFewSteps_AlsoBeyondWhatThePoolKeeps()
        {
            var chunk = new ArraySegment<byte>(new byte[1024]);
            int steps = 0;
            for (int i = 0; i < 4096; i++)
            {
                var before = buffer.Written.Array;
                buffer.WriteBytes(chunk);
                if (buffer.Written.Array != before) steps++;
            }
            Assert.Less(steps, 30);
        }

        [Test]
        public void ItsMemory_GoesBackToThePool_WhenItGrowsAndWhenItIsDisposed()
        {
            buffer.WriteInt(1);
            var small = buffer.Written.Array;
            buffer.WriteBytes(new ArraySegment<byte>(new byte[small.Length]));
            var large = buffer.Written.Array;
            Assert.AreNotSame(small, large);
            AssertInPool(small);
            buffer.Dispose();
            AssertInPool(large);
        }

        private static void AssertInPool(byte[] expected)
        {
            var rented = ArrayPool<byte>.Shared.Rent(expected.Length); // the pool hands out the last one returned
            ArrayPool<byte>.Shared.Return(rented);
            Assert.AreSame(expected, rented);
        }

        [Test]
        public void WritesAndReads_CanAlternate()
        {
            buffer.WriteInt(1);
            Assert.AreEqual(1, buffer.ReadInt());
            Assert.Throws<ByteReadException>(() => buffer.ReadByte());
            buffer.WriteInt(2);
            Assert.AreEqual(4, buffer.Remaining);
            Assert.AreEqual(2, buffer.ReadInt());
        }

        [Test]
        public void Reset_And_Load_StartOver()
        {
            buffer.WriteInt(1);
            buffer.ReadByte();
            buffer.Reset();
            Assert.AreEqual(0, buffer.Remaining);
            Assert.AreEqual(0, buffer.Written.Count);

            buffer.WriteInt(1);
            var data = new byte[] { 5, 6 };
            buffer.Load(data);
            data[0] = 99; // Load copied it
            Assert.AreEqual(2, buffer.Remaining);
            Assert.AreEqual(5, buffer.ReadByte());
            buffer.Load(default);
            Assert.AreEqual(0, buffer.Remaining);
        }

        [Test]
        public void AfterDispose_ItIsEmpty_AndCanBeUsedAgain()
        {
            buffer.WriteInt(1);
            buffer.Dispose();
            buffer.Dispose(); // must not give the same memory back twice
            Assert.AreEqual(0, buffer.Remaining);
            Assert.AreEqual(0, buffer.Written.Count);

            using var other = new PooledByteBuffer();
            buffer.WriteInt(2);
            other.WriteInt(3);
            Assert.AreEqual(2, buffer.ReadInt());
            Assert.AreEqual(3, other.ReadInt());
        }

        [Test]
        public void AWarmedBuffer_DoesNotAllocate()
        {
            var bytes = new ArraySegment<byte>(new byte[300]);
            var copy = new PooledByteBuffer();
            TestDelegate code = () =>
            {
                buffer.Reset();
                buffer.WriteString("item.key");
                buffer.WriteBytes(bytes);
                buffer.WriteBool(true);
                buffer.WriteByte(1);
                buffer.WriteSByte(1);
                buffer.WriteShort(1);
                buffer.WriteUShort(1);
                buffer.WriteInt(1);
                buffer.WriteUInt(1);
                buffer.WriteLong(1);
                buffer.WriteULong(1);
                buffer.WriteFloat(1);
                buffer.WriteDouble(1);
                buffer.WriteGuid(SomeGuid);
                buffer.WriteVector2(Vector2.one);
                buffer.WriteVector3(Vector3.one);
                buffer.WriteVector4(Vector4.one);
                buffer.WriteVector2Int(Vector2Int.one);
                buffer.WriteVector3Int(Vector3Int.one);
                buffer.WriteQuaternion(Quaternion.identity);
                buffer.WriteColor32(new Color32(1, 2, 3, 4));

                copy.Load(new ReadOnlySpan<byte>(buffer.Written.Array, 4 + 8 + 4 + 300, buffer.Written.Count - 316));
                copy.ReadBool();
                copy.ReadByte();
                copy.ReadSByte();
                copy.ReadShort();
                copy.ReadUShort();
                copy.ReadInt();
                copy.ReadUInt();
                copy.ReadLong();
                copy.ReadULong();
                copy.ReadFloat();
                copy.ReadDouble();
                copy.ReadGuid();
                copy.ReadVector2();
                copy.ReadVector3();
                copy.ReadVector4();
                copy.ReadVector2Int();
                copy.ReadVector3Int();
                copy.ReadQuaternion();
                copy.ReadColor32();
            };
            code(); // warm up: grows both buffers, and first calls can JIT or initialise statics

            Assert.That(code, Is.Not.AllocatingGCMemory());
            Assert.AreEqual(0, copy.Remaining);
            copy.Dispose();
        }
    }
}
