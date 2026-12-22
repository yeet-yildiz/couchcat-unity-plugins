using System;
using UnityEngine;

namespace CouchCat.Core
{
    /// <summary>
    /// Writes values as bytes, for the network and for saves. Methods are named per type (not
    /// overloaded) so a write and its read can't silently pick different types.
    /// </summary>
    /// <remarks>
    /// Non-finite values (NaN, infinity) are rejected by <see cref="WriteFloat"/>, <see cref="WriteDouble"/>,
    /// the float vector writes and <see cref="WriteQuaternion"/>, so a bug shows up where the value was
    /// made and not where it is read. To write "unbounded" or "not set", use a flag. A rejected value
    /// throws and writes nothing.
    /// </remarks>
    public interface IByteWriter
    {
        void WriteBool(bool value);
        void WriteByte(byte value);
        void WriteSByte(sbyte value);
        void WriteShort(short value);
        void WriteUShort(ushort value);
        void WriteInt(int value);
        void WriteUInt(uint value);
        void WriteLong(long value);
        void WriteULong(ulong value);
        void WriteFloat(float value);
        void WriteDouble(double value);

        /// <summary>Null is allowed and reads back as null. A string that isn't valid UTF-16 is rejected.</summary>
        void WriteString(string value);

        /// <summary>Length-prefixed. A default (empty) segment reads back as an empty array.</summary>
        void WriteBytes(ArraySegment<byte> value);

        void WriteGuid(Guid value);
        void WriteVector2(Vector2 value);
        void WriteVector3(Vector3 value);
        void WriteVector4(Vector4 value);
        void WriteVector2Int(Vector2Int value);
        void WriteVector3Int(Vector3Int value);
        void WriteQuaternion(Quaternion value);
        void WriteColor32(Color32 value);
    }
}
