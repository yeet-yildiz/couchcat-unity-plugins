using System;

namespace CouchCat.Net
{
    /// <summary>
    /// A player in the game: identity and game state. Exists on every machine, for every player.
    /// </summary>
    /// <remarks>
    /// <para>Has no local or network concepts. Whether a player sits at this screen is answered by
    /// <see cref="IReadOnlyLocalPlayerRegistry"/>, not by the player.</para>
    /// <para>Lifetime: a reference is valid from <see cref="IReadOnlyPlayerRegistry.PlayerAdded"/>
    /// until <see cref="IReadOnlyPlayerRegistry.PlayerRemoved"/>. Implementations remove themselves
    /// from the registry before they are destroyed (in <c>OnDisable</c>), so a destroyed
    /// MonoBehaviour is never reachable through this interface, where Unity's <c>== null</c> check
    /// wouldn't catch it. Drop references on <c>PlayerRemoved</c>; store a <see cref="PlayerId"/>
    /// instead of a reference when you need to keep track longer.</para>
    /// </remarks>
    public interface IGamePlayer
    {
        /// <summary>Unique for the session and identical on every machine.</summary>
        PlayerId Id { get; }

        string DisplayName { get; }

        /// <summary>
        /// Raised on every machine after any replicated field of this player changes
        /// (name, and later team, health...). When networked, values can arrive after the
        /// player was added to the registry, so read state here rather than only once on add.
        /// </summary>
        event Action<IGamePlayer> Changed;
    }
}
