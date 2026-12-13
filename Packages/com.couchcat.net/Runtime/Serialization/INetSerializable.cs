using System;
using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// Writes and reads an intent or message for sending over the network.
    /// </summary>
    /// <remarks>
    /// <para>Needed because Mirror's code generation only covers assemblies that reference Mirror.
    /// The local implementation calls these too, in the Editor and development builds, so a
    /// mismatch shows up in couch play.</para>
    /// <para><see cref="Deserialize"/> must read exactly what <see cref="Serialize"/> wrote, in
    /// the same order. Because it writes into the struct, intents and messages can't be
    /// <c>readonly struct</c>.</para>
    /// <para>On the authority, <see cref="Deserialize"/> reads untrusted client data. Always use
    /// the bounded reads (<see cref="INetReader.ReadString"/>, <see cref="INetReader.ReadBytes"/>)
    /// with a limit that fits the field, and validate values in the handler.</para>
    /// <para>Not covered by a dedicated method: enums (write them as their underlying integer
    /// type and cast back) and lists (write a count, then each item, and bound the count on read).</para>
    /// </remarks>
    public interface INetSerializable
    {
        void Serialize(INetWriter writer);
        void Deserialize(INetReader reader);
    }

    /// <summary>
    /// Network writer. Methods are named per type (not overloaded) so a write and its read
    /// can't silently pick different types.
    /// </summary>
    /// <remarks>
    /// Non-finite values (NaN, infinity) are rejected by <see cref="WriteFloat"/>, <see cref="WriteDouble"/>,
    /// the vector writes and <see cref="WriteQuaternion"/>: the Send call that is serializing logs an
    /// error naming the intent or message type and sends nothing. The bug shows up on the machine
    /// that produced the value, not as a silent drop everywhere else. To send "unbounded" or "none",
    /// use a flag or a sentinel value instead of infinity.
    /// </remarks>
    public interface INetWriter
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

        /// <summary>Null is allowed and reads back as null.</summary>
        void WriteString(string value);

        /// <summary>Length-prefixed. A default (empty) segment reads back as an empty array.</summary>
        void WriteBytes(ArraySegment<byte> value);

        void WriteGuid(Guid value);
        void WriteVector2(Vector2 value);
        void WriteVector3(Vector3 value);
        void WriteVector2Int(Vector2Int value);
        void WriteVector3Int(Vector3Int value);
        void WriteQuaternion(Quaternion value);
        void WriteColor32(Color32 value);
        void WritePlayerId(PlayerId value);
        void WriteNetObjectId(NetObjectId value);
    }

    /// <summary>Network reader. Mirrors <see cref="INetWriter"/>.</summary>
    /// <remarks>
    /// Every read throws <see cref="NetReadException"/> when the data is truncated, a length is
    /// over its limit, or a value is malformed. Malformed includes NaN and infinity in
    /// <see cref="ReadFloat"/>, <see cref="ReadDouble"/>, the vector reads and <see cref="ReadQuaternion"/>,
    /// so those always return finite values (writers never produce them). Nothing else is thrown
    /// for bad data. The pipeline catches it and drops the message:
    /// <list type="bullet">
    /// <item>On the authority, reading a client's intent: it also disconnects that client, since a
    /// valid client never sends malformed data.</item>
    /// <item>On a client, reading a message from the authority: it logs an error naming the message
    /// type and stays connected. This points to a bug or a version mismatch, not an attack.</item>
    /// </list>
    /// </remarks>
    public interface INetReader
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
        /// code units, i.e. <c>string.Length</c>). Throws <see cref="NetReadException"/> if it's longer;
        /// the encoded size is checked against that limit before anything is allocated.
        /// </summary>
        string ReadString(int maxLength);

        /// <summary>Throws <see cref="NetReadException"/> if longer than <paramref name="maxLength"/> bytes.</summary>
        byte[] ReadBytes(int maxLength);

        Guid ReadGuid();
        Vector2 ReadVector2();
        Vector3 ReadVector3();
        Vector2Int ReadVector2Int();
        Vector3Int ReadVector3Int();
        Quaternion ReadQuaternion();
        Color32 ReadColor32();
        PlayerId ReadPlayerId();
        NetObjectId ReadNetObjectId();
    }

    /// <summary>Thrown by <see cref="INetReader"/> on truncated, oversized or malformed data.</summary>
    public sealed class NetReadException : Exception
    {
        public NetReadException(string message) : base(message) { }
        public NetReadException(string message, Exception inner) : base(message, inner) { }
    }
}
