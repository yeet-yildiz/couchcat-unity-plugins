using System;
using CouchCat.Core;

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
    /// the bounded reads (<see cref="IByteReader.ReadString"/>, <see cref="IByteReader.ReadBytes"/>)
    /// with a limit that fits the field, and validate values in the handler.</para>
    /// <para>Not covered by a dedicated method: enums (write them as their underlying integer
    /// type and cast back) and lists (write a count, then each item, and bound the count on read).</para>
    /// </remarks>
    public interface INetSerializable
    {
        void Serialize(INetWriter writer);
        void Deserialize(INetReader reader);
    }

    /// <summary>Network writer: everything in <see cref="IByteWriter"/>, plus the ids that only net knows.</summary>
    /// <remarks>
    /// When a write rejects a value (NaN, infinity, invalid UTF-16), the Send call that is serializing
    /// logs an error naming the intent or message type and sends nothing. The bug shows up on the
    /// machine that produced the value, not as a silent drop everywhere else.
    /// </remarks>
    public interface INetWriter : IByteWriter
    {
        void WritePlayerId(PlayerId value);
        void WriteNetObjectId(NetObjectId value);
    }

    /// <summary>Network reader: everything in <see cref="IByteReader"/>, plus the ids that only net knows.</summary>
    /// <remarks>
    /// Every read throws <see cref="NetReadException"/> for the reasons <see cref="IByteReader"/> gives,
    /// and nothing else for bad data. The pipeline catches it and drops the message:
    /// <list type="bullet">
    /// <item>On the authority, reading a client's intent: it also disconnects that client, since a
    /// valid client never sends malformed data.</item>
    /// <item>On a client, reading a message from the authority: it logs an error naming the message
    /// type and stays connected. This points to a bug or a version mismatch, not an attack.</item>
    /// </list>
    /// </remarks>
    public interface INetReader : IByteReader
    {
        PlayerId ReadPlayerId();
        NetObjectId ReadNetObjectId();
    }

    /// <summary>Thrown by <see cref="INetReader"/> on truncated, oversized or malformed data.</summary>
    public class NetReadException : ByteReadException
    {
        public NetReadException(string message) : base(message) { }
        public NetReadException(string message, Exception inner) : base(message, inner) { }
    }
}
