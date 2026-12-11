namespace CouchCat.Net
{
    /// <summary>
    /// Something the authority tells clients: effects, sounds, UI events.
    /// Replaces Mirror's <c>[ClientRpc]</c> and <c>[TargetRpc]</c>. Implement on a struct.
    /// </summary>
    public interface IMessage { }

    /// <summary>Receives one message type on every machine.</summary>
    public delegate void MessageHandler<T>(in T message)
        where T : struct, IMessage, INetSerializable;

    /// <summary>Sends messages from the authority and delivers them on every machine.</summary>
    /// <remarks>
    /// The host is also a client, so it receives what it sends. Messages reach a machine, not a
    /// local player: when several local players share the machine, subscribers use
    /// <see cref="ILocalPlayerRegistry.TryGetLocalPlayer"/> to find the one a message is for.
    /// Generic with a struct constraint, so messages are never boxed.
    /// </remarks>
    public interface IMessageBus
    {
        /// <summary>Authority only. Delivers to every machine, including the host.</summary>
        void SendToAll<T>(in T message) where T : struct, IMessage, INetSerializable;

        /// <summary>Authority only. Delivers to the machine <paramref name="target"/> plays on (TargetRpc).</summary>
        void SendTo<T>(IGamePlayer target, in T message) where T : struct, IMessage, INetSerializable;

        /// <summary>Authority only. Delivers to every machine except the one <paramref name="except"/> plays on.</summary>
        void SendToAllExcept<T>(IGamePlayer except, in T message) where T : struct, IMessage, INetSerializable;

        /// <summary>Every machine. Several handlers per message type are allowed.</summary>
        void Subscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable;

        /// <summary>Returns false if the handler was not subscribed.</summary>
        bool Unsubscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable;
    }
}
