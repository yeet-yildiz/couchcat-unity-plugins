using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// Writes and reads an intent or message for sending over the network.
    /// </summary>
    /// <remarks>
    /// Needed because Mirror's code generation only covers assemblies that reference Mirror.
    /// <see cref="Deserialize"/> must read exactly what <see cref="Serialize"/> wrote, in the same order.
    /// The local implementation never calls these.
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
    public interface INetWriter
    {
        void WriteBool(bool value);
        void WriteByte(byte value);
        void WriteInt(int value);
        void WriteUInt(uint value);
        void WriteLong(long value);
        void WriteFloat(float value);
        void WriteDouble(double value);
        void WriteString(string value);
        void WriteVector2(Vector2 value);
        void WriteVector3(Vector3 value);
        void WriteQuaternion(Quaternion value);
        void WriteColor32(Color32 value);
        void WritePlayerId(PlayerId value);
        void WriteNetObjectId(NetObjectId value);
    }

    /// <summary>Network reader. Mirrors <see cref="INetWriter"/>.</summary>
    public interface INetReader
    {
        bool ReadBool();
        byte ReadByte();
        int ReadInt();
        uint ReadUInt();
        long ReadLong();
        float ReadFloat();
        double ReadDouble();
        string ReadString();
        Vector2 ReadVector2();
        Vector3 ReadVector3();
        Quaternion ReadQuaternion();
        Color32 ReadColor32();
        PlayerId ReadPlayerId();
        NetObjectId ReadNetObjectId();
    }
}
