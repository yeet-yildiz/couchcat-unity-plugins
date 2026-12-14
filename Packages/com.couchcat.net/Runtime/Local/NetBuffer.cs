using System;
using System.Buffers.Binary;
using System.Text;
using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>Thrown by <see cref="NetBufferWriter"/> for values that must not be sent (NaN, infinity, invalid UTF-16).</summary>
    internal sealed class NetWriteException : Exception
    {
        public NetWriteException(string message) : base(message) { }
    }

    /// <summary>
    /// In-memory <see cref="INetWriter"/>: little-endian, length-prefixed strings and bytes.
    /// The local implementation uses it to round-trip intents and messages.
    /// </summary>
    internal sealed class NetBufferWriter : INetWriter
    {
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private byte[] buffer = new byte[256];
        private int length;

        public ArraySegment<byte> Written => new ArraySegment<byte>(buffer, 0, length);

        public void Reset() => length = 0;

        public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

        public void WriteByte(byte value) => Take(1)[0] = value;
        public void WriteSByte(sbyte value) => Take(1)[0] = unchecked((byte)value);
        public void WriteShort(short value) => BinaryPrimitives.WriteInt16LittleEndian(Take(2), value);
        public void WriteUShort(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Take(2), value);
        public void WriteInt(int value) => BinaryPrimitives.WriteInt32LittleEndian(Take(4), value);
        public void WriteUInt(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Take(4), value);
        public void WriteLong(long value) => BinaryPrimitives.WriteInt64LittleEndian(Take(8), value);
        public void WriteULong(ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Take(8), value);

        public void WriteFloat(float value)
        {
            if (!float.IsFinite(value)) throw new NetWriteException($"WriteFloat got {value}; only finite values can be sent.");
            WriteInt(BitConverter.SingleToInt32Bits(value));
        }

        public void WriteDouble(double value)
        {
            if (!double.IsFinite(value)) throw new NetWriteException($"WriteDouble got {value}; only finite values can be sent.");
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
                byteCount = Utf8.GetByteCount(value);
            }
            catch (EncoderFallbackException)
            {
                // A lone surrogate, e.g. a string cut in the middle of an emoji. Checked before
                // writing, so a rejected string writes nothing at all.
                throw new NetWriteException("WriteString got a string that isn't valid UTF-16 (a lone surrogate, often from cutting a string in the middle of an emoji).");
            }
            WriteInt(byteCount);
            Utf8.GetBytes(value, Take(byteCount));
        }

        public void WriteBytes(ArraySegment<byte> value)
        {
            WriteInt(value.Count);
            if (value.Count > 0) value.AsSpan().CopyTo(Take(value.Count));
        }

        public void WriteGuid(Guid value) => value.TryWriteBytes(Take(16));

        public void WriteVector2(Vector2 value)
        {
            if (!AllFinite(value.x, value.y, 0f, 0f)) throw NotFinite(nameof(WriteVector2), value);
            WriteFloat(value.x);
            WriteFloat(value.y);
        }

        public void WriteVector3(Vector3 value)
        {
            if (!AllFinite(value.x, value.y, value.z, 0f)) throw NotFinite(nameof(WriteVector3), value);
            WriteFloat(value.x);
            WriteFloat(value.y);
            WriteFloat(value.z);
        }

        public void WriteVector2Int(Vector2Int value)
        {
            WriteInt(value.x);
            WriteInt(value.y);
        }

        public void WriteVector3Int(Vector3Int value)
        {
            WriteInt(value.x);
            WriteInt(value.y);
            WriteInt(value.z);
        }

        public void WriteQuaternion(Quaternion value)
        {
            if (!AllFinite(value.x, value.y, value.z, value.w)) throw NotFinite(nameof(WriteQuaternion), value);
            WriteFloat(value.x);
            WriteFloat(value.y);
            WriteFloat(value.z);
            WriteFloat(value.w);
        }

        public void WriteColor32(Color32 value)
        {
            var bytes = Take(4);
            bytes[0] = value.r;
            bytes[1] = value.g;
            bytes[2] = value.b;
            bytes[3] = value.a;
        }

        public void WritePlayerId(PlayerId value) => WriteInt(value.Value);
        public void WriteNetObjectId(NetObjectId value) => WriteUInt(value.Value);

        // Checked before writing, so a rejected vector writes nothing at all.
        private static bool AllFinite(float a, float b, float c, float d) =>
            float.IsFinite(a) && float.IsFinite(b) && float.IsFinite(c) && float.IsFinite(d);

        private static NetWriteException NotFinite(string method, object value) =>
            new NetWriteException($"{method} got {value}; only finite values can be sent.");

        private Span<byte> Take(int count)
        {
            if (length + count > buffer.Length)
                Array.Resize(ref buffer, Math.Max(buffer.Length * 2, length + count));
            var span = new Span<byte>(buffer, length, count);
            length += count;
            return span;
        }
    }

    /// <summary>
    /// In-memory <see cref="INetReader"/> for what <see cref="NetBufferWriter"/> wrote. Throws
    /// <see cref="NetReadException"/> on truncated, oversized or malformed data, as the contract requires.
    /// </summary>
    internal sealed class NetBufferReader : INetReader
    {
        private byte[] buffer = Array.Empty<byte>();
        private int position;
        private int end;

        public int Remaining => end - position;

        public void Reset(ArraySegment<byte> data)
        {
            buffer = data.Array ?? Array.Empty<byte>();
            position = data.Offset;
            end = data.Offset + data.Count;
        }

        public bool ReadBool()
        {
            byte value = ReadByte();
            if (value > 1) throw new NetReadException($"ReadBool got {value}; expected 0 or 1.");
            return value == 1;
        }

        public byte ReadByte() => Take(1)[0];
        public sbyte ReadSByte() => unchecked((sbyte)Take(1)[0]);
        public short ReadShort() => BinaryPrimitives.ReadInt16LittleEndian(Take(2));
        public ushort ReadUShort() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public int ReadInt() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public uint ReadUInt() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public long ReadLong() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
        public ulong ReadULong() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));

        public float ReadFloat()
        {
            float value = BitConverter.Int32BitsToSingle(ReadInt());
            if (!float.IsFinite(value)) throw new NetReadException($"ReadFloat got {value}; only finite values are valid.");
            return value;
        }

        public double ReadDouble()
        {
            double value = BitConverter.Int64BitsToDouble(ReadLong());
            if (!double.IsFinite(value)) throw new NetReadException($"ReadDouble got {value}; only finite values are valid.");
            return value;
        }

        public string ReadString(int maxLength)
        {
            if (maxLength < 0) throw new ArgumentOutOfRangeException(nameof(maxLength));
            int byteCount = ReadInt();
            if (byteCount == -1) return null;
            if (byteCount < 0) throw new NetReadException($"ReadString got length {byteCount}.");
            // One UTF-16 code unit takes at most 3 UTF-8 bytes, so this bounds the string before allocating.
            if (byteCount > maxLength * 3L)
                throw new NetReadException($"ReadString: {byteCount} bytes can't fit in {maxLength} characters.");

            var bytes = Take(byteCount);
            string value;
            try
            {
                value = NetBufferWriter.Utf8.GetString(bytes);
            }
            catch (ArgumentException e) // DecoderFallbackException: invalid UTF-8
            {
                throw new NetReadException("ReadString got invalid UTF-8.", e);
            }
            if (value.Length > maxLength)
                throw new NetReadException($"ReadString got {value.Length} characters; the limit is {maxLength}.");
            return value;
        }

        public byte[] ReadBytes(int maxLength)
        {
            if (maxLength < 0) throw new ArgumentOutOfRangeException(nameof(maxLength));
            int count = ReadInt();
            if (count < 0) throw new NetReadException($"ReadBytes got length {count}.");
            if (count > maxLength) throw new NetReadException($"ReadBytes got {count} bytes; the limit is {maxLength}.");
            return Take(count).ToArray();
        }

        public Guid ReadGuid() => new Guid(Take(16));

        public Vector2 ReadVector2() => new Vector2(ReadFloat(), ReadFloat());
        public Vector3 ReadVector3() => new Vector3(ReadFloat(), ReadFloat(), ReadFloat());
        public Vector2Int ReadVector2Int() => new Vector2Int(ReadInt(), ReadInt());
        public Vector3Int ReadVector3Int() => new Vector3Int(ReadInt(), ReadInt(), ReadInt());
        public Quaternion ReadQuaternion() => new Quaternion(ReadFloat(), ReadFloat(), ReadFloat(), ReadFloat());

        public Color32 ReadColor32()
        {
            var bytes = Take(4);
            return new Color32(bytes[0], bytes[1], bytes[2], bytes[3]);
        }

        public PlayerId ReadPlayerId() => new PlayerId(ReadInt());
        public NetObjectId ReadNetObjectId() => new NetObjectId(ReadUInt());

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count > Remaining)
                throw new NetReadException($"Data ended early: needed {count} bytes, {Remaining} left.");
            var span = new ReadOnlySpan<byte>(buffer, position, count);
            position += count;
            return span;
        }
    }
}
