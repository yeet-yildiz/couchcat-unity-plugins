using System;
using System.Buffers;

namespace CouchCat.Core
{
    /// <summary>Something whose whole state can be saved as bytes and restored from them.</summary>
    /// <remarks>
    /// The bytes are opaque to whoever stores them. The source puts its own version in, so it can
    /// recognise data it can no longer read.
    /// </remarks>
    public interface ISnapshotSource
    {
        /// <summary>
        /// Appends the current state to <paramref name="output"/> without changing it. If this throws,
        /// discard what was written.
        /// </summary>
        void Capture(IBufferWriter<byte> output);

        /// <summary>
        /// Replaces the current state with a captured one. All or nothing: throws
        /// <see cref="ByteReadException"/> if <paramref name="data"/> can't be read, and the state is
        /// then unchanged. The data is only valid during the call.
        /// </summary>
        void Restore(ReadOnlySpan<byte> data);
    }
}
