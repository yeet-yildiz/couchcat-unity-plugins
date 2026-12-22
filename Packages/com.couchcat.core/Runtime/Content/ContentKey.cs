using System;
using System.Text;

namespace CouchCat.Core
{
    /// <summary>
    /// Identifies a piece of content (an item, an NPC, a prefab) by the 64-bit hash of its string id,
    /// the same on every machine and in every build. Use it instead of an enum value, which shifts
    /// when entries are added.
    /// </summary>
    /// <remarks>
    /// <para>For use at runtime, on the wire and in saves. An asset stores the string id and computes
    /// the key from it: Unity can't serialize this type, on purpose.</para>
    /// <para>Two different ids could get the same key. That is very unlikely, but the owner of a
    /// catalog must check for it.</para>
    /// <para>Comparisons and lookups never box.</para>
    /// </remarks>
    public readonly struct ContentKey : IEquatable<ContentKey>
    {
        private const int StackBytes = 256;

        // Throws on a lone surrogate. The default encoding replaces it, so broken ids would share a key.
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        /// <summary>No content. <see cref="IsValid"/> is false.</summary>
        public static readonly ContentKey None = default;

        /// <summary>For a value that was read back, for example from a message. Otherwise use <see cref="FromId"/>.</summary>
        public ContentKey(ulong value) => Value = value;

        /// <summary>The xxHash64 (seed 0) of the id's UTF-8 bytes. <c>0</c> is reserved for <see cref="None"/>.</summary>
        public ulong Value { get; }

        public bool IsValid => Value != 0;

        /// <summary>
        /// The key of a string id. Ids are compared exactly: case, spaces and the way an accented
        /// letter is written all count. Compute it once and keep it, rather than per frame.
        /// </summary>
        /// <exception cref="ArgumentException">The id is null, empty or not valid UTF-16.</exception>
        public static ContentKey FromId(string id)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A content id can't be null or empty.", nameof(id));
            int count = Utf8.GetByteCount(id);
            Span<byte> bytes = count <= StackBytes ? stackalloc byte[StackBytes] : new byte[count];
            bytes = bytes.Slice(0, Utf8.GetBytes(id, bytes));
            return new ContentKey(XxHash64.Compute(bytes));
        }

        public bool Equals(ContentKey other) => Value == other.Value;
        public override bool Equals(object obj) => obj is ContentKey other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => IsValid ? $"ContentKey#{Value:X16}" : "ContentKey#None";

        public static bool operator ==(ContentKey a, ContentKey b) => a.Value == b.Value;
        public static bool operator !=(ContentKey a, ContentKey b) => a.Value != b.Value;
    }
}
