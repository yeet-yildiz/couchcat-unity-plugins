using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using UnityEngine;

namespace CouchCat.Core
{
    /// <summary>
    /// An in-memory <see cref="IByteWriter"/> and <see cref="IByteReader"/>. Writes go to the end, and
    /// reads start at the first byte.
    /// </summary>
    /// <remarks>
    /// <para>Keep one and <see cref="Reset"/> it for each use: once it has grown to the size you need,
    /// writing allocates nothing. Reading allocates only the results of <see cref="ReadString"/> and
    /// <see cref="ReadBytes"/>.</para>
    /// <para>The memory comes from <see cref="ArrayPool{T}.Shared"/>. <see cref="Dispose"/> gives it
    /// back. Not thread-safe.</para>
    /// <para>It holds at most 2,147,483,591 bytes, the longest array .NET allows. A write that doesn't fit
    /// throws <see cref="InvalidOperationException"/>. A write that throws, for this or any other reason,
    /// writes nothing.</para>
    /// <para>Numbers are little-endian. Strings (UTF-8) and byte arrays start with their length in bytes
    /// as an int, and a null string is the length -1. Saves and other machines depend on this format, so
    /// it must not change.</para>
    /// <para>A derived class can throw its own exceptions, see <see cref="CreateReadError"/>.</para>
    /// </remarks>
    public class PooledByteBuffer : IByteWriter, IByteReader, IDisposable
    {
        private const int InitialCapacity = 256;
        private const int MaxCapacity = 0x7FFFFFC7; // the longest byte array .NET allows

        private byte[] buffer = Array.Empty<byte>();
        private int length;
        private int position;

        /// <summary>Everything written since the last <see cref="Reset"/>. Valid until the buffer is written to, loaded, reset or disposed.</summary>
        public ArraySegment<byte> Written => new ArraySegment<byte>(buffer, 0, length);

        /// <summary>How many bytes are left to read.</summary>
        public int Remaining => length - position;

        /// <summary>Empties the buffer but keeps its memory.</summary>
        public void Reset()
        {
            length = 0;
            position = 0;
        }

        /// <summary>Replaces the contents with a copy of <paramref name="data"/>, to read it from the start.</summary>
        public void Load(ReadOnlySpan<byte> data)
        {
            Reset();
            data.CopyTo(Reserve(data.Length));
        }

        /// <summary>Empties the buffer and gives its memory back to the pool. It can still be used, and then rents again.</summary>
        public void Dispose()
        {
            Reset();
            var returned = buffer;
            buffer = Array.Empty<byte>();
            if (returned.Length > 0) ArrayPool<byte>.Shared.Return(returned);
        }

        /// <summary>Creates the exception for data that can't be read. Every read error is made here.</summary>
        protected virtual Exception CreateReadError(string message) => new ByteReadException(message);

        /// <summary>Creates the exception for a value that must not be written. Every rejected value ends up here.</summary>
        protected virtual Exception CreateWriteError(string message) => new ByteWriteException(message);

        // ---- Writing ----

        public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

        public void WriteByte(byte value) => Reserve(1)[0] = value;
        public void WriteSByte(sbyte value) => Reserve(1)[0] = unchecked((byte)value);
        public void WriteShort(short value) => BinaryPrimitives.WriteInt16LittleEndian(Reserve(2), value);
        public void WriteUShort(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Reserve(2), value);
        public void WriteInt(int value) => BinaryPrimitives.WriteInt32LittleEndian(Reserve(4), value);
        public void WriteUInt(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Reserve(4), value);
        public void WriteLong(long value) => BinaryPrimitives.WriteInt64LittleEndian(Reserve(8), value);
        public void WriteULong(ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Reserve(8), value);

        public void WriteFloat(float value)
        {
            if (!float.IsFinite(value)) throw NotFinite(nameof(WriteFloat), value);
            WriteInt(BitConverter.SingleToInt32Bits(value));
        }

        public void WriteDouble(double value)
        {
            if (!double.IsFinite(value)) throw NotFinite(nameof(WriteDouble), value);
            WriteLong(BitConverter.DoubleToInt64Bits(value));
        }

        public void WriteString(string value)
        {
            if (value == null)
            {
                WriteInt(-1);
                return;
            }
            int byteCount;
            try
            {
                byteCount = StrictUtf8.Encoding.GetByteCount(value);
            }
            catch (EncoderFallbackException)
            {
                // A lone surrogate, e.g. a string cut in the middle of an emoji. Checked before
                // writing, so a rejected string writes nothing at all.
                throw CreateWriteError("WriteString got a string that isn't valid UTF-16 (a lone surrogate, often from cutting a string in the middle of an emoji).");
            }
            Ensure(4L + byteCount);
            WriteInt(byteCount);
            StrictUtf8.Encoding.GetBytes(value, Reserve(byteCount));
        }

        public void WriteBytes(ArraySegment<byte> value)
        {
            Ensure(4L + value.Count);
            WriteInt(value.Count);
            value.AsSpan().CopyTo(Reserve(value.Count));
        }

        public void WriteGuid(Guid value) => value.TryWriteBytes(Reserve(16));

        public void WriteVector2(Vector2 value)
        {
            if (!AllFinite(value.x, value.y, 0f, 0f)) throw NotFinite(nameof(WriteVector2), value);
            Ensure(8);
            WriteFloat(value.x);
            WriteFloat(value.y);
        }

        public void WriteVector3(Vector3 value)
        {
            if (!AllFinite(value.x, value.y, value.z, 0f)) throw NotFinite(nameof(WriteVector3), value);
            Ensure(12);
            WriteFloat(value.x);
            WriteFloat(value.y);
            WriteFloat(value.z);
        }

        public void WriteVector4(Vector4 value)
        {
            if (!AllFinite(value.x, value.y, value.z, value.w)) throw NotFinite(nameof(WriteVector4), value);
            Ensure(16);
            WriteFloat(value.x);
            WriteFloat(value.y);
            WriteFloat(value.z);
            WriteFloat(value.w);
        }

        public void WriteVector2Int(Vector2Int value)
        {
            Ensure(8);
            WriteInt(value.x);
            WriteInt(value.y);
        }

        public void WriteVector3Int(Vector3Int value)
        {
            Ensure(12);
            WriteInt(value.x);
            WriteInt(value.y);
            WriteInt(value.z);
        }

        public void WriteQuaternion(Quaternion value)
        {
            if (!AllFinite(value.x, value.y, value.z, value.w)) throw NotFinite(nameof(WriteQuaternion), value);
            Ensure(16);
            WriteFloat(value.x);
            WriteFloat(value.y);
            WriteFloat(value.z);
            WriteFloat(value.w);
        }

        public void WriteColor32(Color32 value)
        {
            var bytes = Reserve(4);
            bytes[0] = value.r;
            bytes[1] = value.g;
            bytes[2] = value.b;
            bytes[3] = value.a;
        }

        // Checked before writing, so a rejected vector writes nothing at all.
        private static bool AllFinite(float a, float b, float c, float d) =>
            float.IsFinite(a) && float.IsFinite(b) && float.IsFinite(c) && float.IsFinite(d);

        private Exception NotFinite(string method, object value) =>
            CreateWriteError($"{method} got {value}; only finite values can be written.");

        private Span<byte> Reserve(int count)
        {
            Ensure(count);
            var span = new Span<byte>(buffer, length, count);
            length += count;
            return span;
        }

        // Called first by writes of more than one part, so one that doesn't fit writes nothing at all.
        private void Ensure(long count)
        {
            if (count > buffer.Length - length) Grow(count);
        }

        private void Grow(long count)
        {
            long needed = length + count;
            if (needed > MaxCapacity) throw new InvalidOperationException($"A buffer can't hold {needed} bytes; the limit is {MaxCapacity}.");
            long capacity = Math.Max(Math.Max(needed, InitialCapacity), Math.Min(buffer.Length * 2L, MaxCapacity));
            var old = buffer;
            var grown = ArrayPool<byte>.Shared.Rent((int)capacity);
            Buffer.BlockCopy(old, 0, grown, 0, length);
            buffer = grown;
            if (old.Length > 0) ArrayPool<byte>.Shared.Return(old);
        }

        // ---- Reading ----

        public bool ReadBool()
        {
            byte value = ReadByte();
            if (value > 1) throw CreateReadError($"ReadBool got {value}; expected 0 or 1.");
            return value == 1;
        }

        public byte ReadByte() => Consume(1)[0];
        public sbyte ReadSByte() => unchecked((sbyte)Consume(1)[0]);
        public short ReadShort() => BinaryPrimitives.ReadInt16LittleEndian(Consume(2));
        public ushort ReadUShort() => BinaryPrimitives.ReadUInt16LittleEndian(Consume(2));
        public int ReadInt() => BinaryPrimitives.ReadInt32LittleEndian(Consume(4));
        public uint ReadUInt() => BinaryPrimitives.ReadUInt32LittleEndian(Consume(4));
        public long ReadLong() => BinaryPrimitives.ReadInt64LittleEndian(Consume(8));
        public ulong ReadULong() => BinaryPrimitives.ReadUInt64LittleEndian(Consume(8));

        public float ReadFloat()
        {
            float value = BitConverter.Int32BitsToSingle(ReadInt());
            if (!float.IsFinite(value)) throw CreateReadError($"ReadFloat got {value}; only finite values are valid.");
            return value;
        }

        public double ReadDouble()
        {
            double value = BitConverter.Int64BitsToDouble(ReadLong());
            if (!double.IsFinite(value)) throw CreateReadError($"ReadDouble got {value}; only finite values are valid.");
            return value;
        }

        public string ReadString(int maxLength)
        {
            if (maxLength < 0) throw new ArgumentOutOfRangeException(nameof(maxLength));
            int byteCount = ReadInt();
            if (byteCount == -1) return null;
            if (byteCount < 0) throw CreateReadError($"ReadString got length {byteCount}.");
            // One UTF-16 code unit takes at most 3 UTF-8 bytes, so this bounds the string before allocating.
            if (byteCount > maxLength * 3L)
                throw CreateReadError($"ReadString: {byteCount} bytes can't fit in {maxLength} characters.");

            var bytes = Consume(byteCount);
            string value;
            try
            {
                value = StrictUtf8.Encoding.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                throw CreateReadError("ReadString got invalid UTF-8.");
            }
            if (value.Length > maxLength)
                throw CreateReadError($"ReadString got {value.Length} characters; the limit is {maxLength}.");
            return value;
        }

        public byte[] ReadBytes(int maxLength)
        {
            if (maxLength < 0) throw new ArgumentOutOfRangeException(nameof(maxLength));
            int count = ReadInt();
            if (count < 0) throw CreateReadError($"ReadBytes got length {count}.");
            if (count > maxLength) throw CreateReadError($"ReadBytes got {count} bytes; the limit is {maxLength}.");
            return Consume(count).ToArray();
        }

        public Guid ReadGuid() => new Guid(Consume(16));

        public Vector2 ReadVector2() => new Vector2(ReadFloat(), ReadFloat());
        public Vector3 ReadVector3() => new Vector3(ReadFloat(), ReadFloat(), ReadFloat());
        public Vector4 ReadVector4() => new Vector4(ReadFloat(), ReadFloat(), ReadFloat(), ReadFloat());
        public Vector2Int ReadVector2Int() => new Vector2Int(ReadInt(), ReadInt());
        public Vector3Int ReadVector3Int() => new Vector3Int(ReadInt(), ReadInt(), ReadInt());
        public Quaternion ReadQuaternion() => new Quaternion(ReadFloat(), ReadFloat(), ReadFloat(), ReadFloat());

        public Color32 ReadColor32()
        {
            var bytes = Consume(4);
            return new Color32(bytes[0], bytes[1], bytes[2], bytes[3]);
        }

        private ReadOnlySpan<byte> Consume(int count)
        {
            if (count > Remaining)
                throw CreateReadError($"Data ended early: needed {count} bytes, {Remaining} left.");
            var span = new ReadOnlySpan<byte>(buffer, position, count);
            position += count;
            return span;
        }
    }
}
