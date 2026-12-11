using System;

namespace CouchCat.Net
{
    /// <summary>
    /// Identifies a player for the whole session. The value is identical on every machine.
    /// </summary>
    /// <remarks>
    /// Assigned by the implementation (the authority, when networked), never by a registry.
    /// <c>0</c> is reserved for <see cref="None"/>, so implementations start counting at 1.
    /// Implements <see cref="IEquatable{T}"/>, so comparisons and dictionary lookups never box.
    /// </remarks>
    public readonly struct PlayerId : IEquatable<PlayerId>
    {
        /// <summary>No player. <see cref="IsValid"/> is false.</summary>
        public static readonly PlayerId None = default;

        public PlayerId(int value) => Value = value;

        public int Value { get; }

        public bool IsValid => Value != 0;

        public bool Equals(PlayerId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is PlayerId other && Equals(other);
        public override int GetHashCode() => Value;
        public override string ToString() => IsValid ? $"Player#{Value}" : "Player#None";

        public static bool operator ==(PlayerId a, PlayerId b) => a.Value == b.Value;
        public static bool operator !=(PlayerId a, PlayerId b) => a.Value != b.Value;
    }
}
