namespace CouchCat.Net
{
    /// <summary>
    /// Something the authority tells clients: effects, sounds, UI events.
    /// Replaces Mirror's <c>[ClientRpc]</c> and <c>[TargetRpc]</c>. Implement on a (non-readonly)
    /// struct, because <see cref="INetSerializable.Deserialize"/> writes into it.
    /// </summary>
    public interface IMessage { }

    /// <summary>Receives one message type on every machine.</summary>
    /// <param name="target">
    /// For <see cref="IMessageBus.SendTo{T}"/>: the player it was addressed to, always a local
    /// player on this machine, so a handler serving several local players can tell who it's for.
    /// Null for <see cref="IMessageBus.SendToAll{T}"/> and <see cref="IMessageBus.SendToAllExcept{T}"/>.
    /// Resolved from its <see cref="PlayerId"/> when the handler is about to run: if the target is no
    /// longer a local player on this machine by then, the message is dropped, so a non-null target
    /// is always registered.
    /// </param>
    public delegate void MessageHandler<T>(in T message, IGamePlayer target)
        where T : struct, IMessage, INetSerializable;

    /// <summary>Sends messages from the authority and delivers them on every machine.</summary>
    /// <remarks>
    /// <para>Delivery: reliable and in send order. Handlers never run inside a Send call, not even
    /// on the host or in local play. The host is also a client, so it receives what it sends.</para>
    /// <para>A message sent after <see cref="ISpawner.Spawn"/> is delivered after <see cref="ISpawner.Spawned"/>
    /// was raised for that object, on every machine, so <see cref="NetObjectId"/>s in it resolve.</para>
    /// <para>Messages are not replayed to players who join later. Anything a late joiner must
    /// know belongs in replicated state (<see cref="INetVar{T}"/>), not in a message.</para>
    /// <para>Generic with a struct constraint, so messages are never boxed. C# can't infer
    /// <typeparamref name="T"/> from a method group: write <c>Subscribe&lt;Damaged&gt;(OnDamaged)</c>,
    /// and subscribe methods rather than lambdas so <c>Unsubscribe</c> can find them.</para>
    /// </remarks>
    public interface IMessageBus
    {
        /// <summary>
        /// Authority only: on other machines it logs an error and does nothing.
        /// Delivers to every machine, including the host, with a null target.
        /// </summary>
        void SendToAll<T>(in T message) where T : struct, IMessage, INetSerializable;

        /// <summary>
        /// Authority only: on other machines it logs an error and does nothing.
        /// Delivers only to the machine <paramref name="target"/> plays on, with
        /// <paramref name="target"/> passed to the handlers (TargetRpc). Logs an error and does
        /// nothing if <paramref name="target"/> isn't a registered player.
        /// </summary>
        void SendTo<T>(IGamePlayer target, in T message) where T : struct, IMessage, INetSerializable;

        /// <summary>
        /// Authority only: on other machines it logs an error and does nothing.
        /// Delivers to every machine except the one <paramref name="except"/> plays on, with a
        /// null target. Other local players on that machine don't receive it either.
        /// </summary>
        void SendToAllExcept<T>(IGamePlayer except, in T message) where T : struct, IMessage, INetSerializable;

        /// <summary>Every machine. Several handlers per message type are allowed.</summary>
        void Subscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable;

        /// <summary>Returns false if the handler was not subscribed.</summary>
        bool Unsubscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable;
    }
}
