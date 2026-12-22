using System;
using System.Buffers.Binary;

namespace CouchCat.Core
{
    /// <summary>
    /// The xxHash64 hash (seed 0): fast, and the same on every platform. Not for security: anyone
    /// can make data with a given hash.
    /// </summary>
    /// <remarks>Follows the <see href="https://github.com/Cyan4973/xxHash/blob/dev/doc/xxhash_spec.md">xxHash specification</see>.</remarks>
    public static class XxHash64
    {
        private const ulong Prime1 = 0x9E3779B185EBCA87;
        private const ulong Prime2 = 0xC2B2AE3D27D4EB4F;
        private const ulong Prime3 = 0x165667B19E3779F9;
        private const ulong Prime4 = 0x85EBCA77C2B2AE63;
        private const ulong Prime5 = 0x27D4EB2F165667C5;

        public static ulong Compute(ReadOnlySpan<byte> data)
        {
            unchecked // the arithmetic wraps, even if a project compiles with -checked+
            {
                ulong hash;
                var rest = data;
                if (rest.Length >= 32)
                {
                    ulong a = Prime1 + Prime2, b = Prime2, c = 0, d = 0 - Prime1;
                    for (; rest.Length >= 32; rest = rest.Slice(32))
                    {
                        a = Round(a, ReadULong(rest));
                        b = Round(b, ReadULong(rest.Slice(8)));
                        c = Round(c, ReadULong(rest.Slice(16)));
                        d = Round(d, ReadULong(rest.Slice(24)));
                    }
                    hash = RotateLeft(a, 1) + RotateLeft(b, 7) + RotateLeft(c, 12) + RotateLeft(d, 18);
                    hash = Merge(Merge(Merge(Merge(hash, a), b), c), d);
                }
                else
                {
                    hash = Prime5;
                }
                hash += (ulong)data.Length;

                for (; rest.Length >= 8; rest = rest.Slice(8))
                    hash = RotateLeft(hash ^ Round(0, ReadULong(rest)), 27) * Prime1 + Prime4;
                if (rest.Length >= 4)
                {
                    hash = RotateLeft(hash ^ BinaryPrimitives.ReadUInt32LittleEndian(rest) * Prime1, 23) * Prime2 + Prime3;
                    rest = rest.Slice(4);
                }
                foreach (byte value in rest)
                    hash = RotateLeft(hash ^ value * Prime5, 11) * Prime1;

                hash = (hash ^ hash >> 33) * Prime2;
                hash = (hash ^ hash >> 29) * Prime3;
                return hash ^ hash >> 32;
            }
        }

        private static ulong Round(ulong lane, ulong input) => unchecked(RotateLeft(lane + input * Prime2, 31) * Prime1);
        private static ulong Merge(ulong hash, ulong lane) => unchecked((hash ^ Round(0, lane)) * Prime1 + Prime4);
        private static ulong ReadULong(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt64LittleEndian(data);
        private static ulong RotateLeft(ulong value, int bits) => value << bits | value >> 64 - bits;
    }
}
