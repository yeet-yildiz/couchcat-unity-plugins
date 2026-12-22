using System;
using CouchCat.Core;

namespace CouchCat.Net.Local
{
    /// <summary>Thrown by <see cref="NetBufferWriter"/> for values that must not be sent (NaN, infinity, invalid UTF-16).</summary>
    internal sealed class NetWriteException : ByteWriteException
    {
        public NetWriteException(string message) : base(message) { }
    }

    /// <summary>
    /// In-memory <see cref="INetWriter"/>. The local implementation uses it to round-trip intents and messages.
    /// </summary>
    internal sealed class NetBufferWriter : PooledByteBuffer, INetWriter
    {
        public void WritePlayerId(PlayerId value) => WriteInt(value.Value);
        public void WriteNetObjectId(NetObjectId value) => WriteUInt(value.Value);

        protected override Exception CreateWriteError(string message) => new NetWriteException(message);
    }

    /// <summary>
    /// In-memory <see cref="INetReader"/> for what <see cref="NetBufferWriter"/> wrote. Throws
    /// <see cref="NetReadException"/> on truncated, oversized or malformed data, as the contract requires.
    /// </summary>
    internal sealed class NetBufferReader : PooledByteBuffer, INetReader
    {
        public void Reset(ArraySegment<byte> data) => Load(data);

        public PlayerId ReadPlayerId() => new PlayerId(ReadInt());
        public NetObjectId ReadNetObjectId() => new NetObjectId(ReadUInt());

        protected override Exception CreateReadError(string message) => new NetReadException(message);
    }
}
