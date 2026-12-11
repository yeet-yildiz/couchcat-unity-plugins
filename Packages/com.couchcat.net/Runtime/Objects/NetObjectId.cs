using System;

namespace CouchCat.Net
{
    /// <summary>
    /// Identifies a networked object, identical on every machine. Use it to refer to objects in
    /// intents and messages: a GameObject reference means nothing on another machine.
    /// </summary>
    /// <remarks><c>0</c> is reserved for <see cref="None"/>. Comparisons and lookups never box.</remarks>
    public readonly struct NetObjectId : IEquatable<NetObjectId>
    {
        /// <summary>No object. <see cref="IsValid"/> is false.</summary>
        public static readonly NetObjectId None = default;

        public NetObjectId(uint value) => Value = value;

        public uint Value { get; }

        public bool IsValid => Value != 0;

        public bool Equals(NetObjectId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is NetObjectId other && Equals(other);
        public override int GetHashCode() => unchecked((int)Value); // safe even if a project compiles with -checked+
        public override string ToString() => IsValid ? $"NetObject#{Value}" : "NetObject#None";

        public static bool operator ==(NetObjectId a, NetObjectId b) => a.Value == b.Value;
        public static bool operator !=(NetObjectId a, NetObjectId b) => a.Value != b.Value;
    }
}
