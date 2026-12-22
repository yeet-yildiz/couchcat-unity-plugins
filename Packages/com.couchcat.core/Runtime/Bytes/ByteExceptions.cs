using System;

namespace CouchCat.Core
{
    /// <summary>Thrown by <see cref="IByteReader"/> on truncated, oversized or malformed data.</summary>
    public class ByteReadException : Exception
    {
        public ByteReadException(string message) : base(message) { }
        public ByteReadException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>Thrown by <see cref="PooledByteBuffer"/> for values that must not be written (NaN, infinity, invalid UTF-16).</summary>
    public class ByteWriteException : Exception
    {
        public ByteWriteException(string message) : base(message) { }
    }
}
