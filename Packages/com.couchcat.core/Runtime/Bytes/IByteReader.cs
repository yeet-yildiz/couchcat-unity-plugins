using System;
using UnityEngine;

namespace CouchCat.Core
{
    /// <summary>Reads what an <see cref="IByteWriter"/> wrote, in the same order.</summary>
    /// <remarks>
    /// Every read throws <see cref="ByteReadException"/> when the data is truncated, a length is over
    /// its limit, or a value is malformed. Malformed includes NaN and infinity in <see cref="ReadFloat"/>,
    /// <see cref="ReadDouble"/>, the float vector reads and <see cref="ReadQuaternion"/>, so those always
    /// return finite values. Nothing else is thrown for bad data. Stop reading after a throw: how much
    /// was read by then is not defined.
    /// </remarks>
    public interface IByteReader
    {
        bool ReadBool();
        byte ReadByte();
        sbyte ReadSByte();
        short ReadShort();
        ushort ReadUShort();
        int ReadInt();
        uint ReadUInt();
        long ReadLong();
        ulong ReadULong();
        float ReadFloat();
        double ReadDouble();

        /// <summary>
        /// Returns null if null was written. <paramref name="maxLength"/> counts characters (UTF-16
        /// code units, i.e. <c>string.Length</c>). Throws <see cref="ByteReadException"/> if it's longer;
        /// the encoded size is checked against that limit before anything is allocated.
        /// </summary>
        string ReadString(int maxLength);

        /// <summary>Throws <see cref="ByteReadException"/> if longer than <paramref name="maxLength"/> bytes.</summary>
        byte[] ReadBytes(int maxLength);

        Guid ReadGuid();
        Vector2 ReadVector2();
        Vector3 ReadVector3();
        Vector4 ReadVector4();
        Vector2Int ReadVector2Int();
        Vector3Int ReadVector3Int();
        Quaternion ReadQuaternion();
        Color32 ReadColor32();
    }
}
