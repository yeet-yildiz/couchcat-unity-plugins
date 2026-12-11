namespace CouchCat.Net
{
    /// <summary>
    /// A request from a player to the authority ("interact with door #12", "drop item").
    /// Replaces Mirror's <c>[Command]</c>. Implement on a (non-readonly) struct, because
    /// <see cref="INetSerializable.Deserialize"/> writes into it.
    /// </summary>
    public interface IIntent { }

    /// <summary>Handles one intent type on the authority.</summary>
    /// <param name="from">
    /// The player that sent the intent, validated by the authority. When networked, the client
    /// sends the player's <see cref="PlayerId"/> and the authority checks that the id belongs to
    /// a player played through the sending connection (one connection can carry several local
    /// players). If it doesn't, the intent is dropped and logged, and the handler never runs.
    /// The id is resolved again when the handler is about to run: if the player was removed in the
    /// meantime (left, despawned), the intent is dropped, so <paramref name="from"/> is always a
    /// registered player.
    /// </param>
    public delegate void IntentHandler<T>(IGamePlayer from, in T intent)
        where T : struct, IIntent, INetSerializable;

    /// <summary>Sends intents to the authority. Used on every machine.</summary>
    /// <remarks>
    /// Delivery: reliable and in order per sending machine. The handler never runs inside
    /// <see cref="Send{T}"/>, not even on the authority or in local play: it runs later, so code
    /// behaves the same locally and online.
    /// </remarks>
    public interface IIntentSink
    {
        /// <summary>
        /// Sends <paramref name="intent"/> to the authority, where the registered
        /// <see cref="IntentHandler{T}"/> runs. Game logic lives in that handler and exists once.
        /// </summary>
        /// <param name="from">
        /// A local player on this machine. Otherwise this logs an error and sends nothing.
        /// </param>
        /// <remarks>Generic with a struct constraint, so the intent is never boxed.</remarks>
        void Send<T>(IGamePlayer from, in T intent) where T : struct, IIntent, INetSerializable;
    }

    /// <summary>Where each intent type gets its handler.</summary>
    /// <remarks>
    /// Handlers only run on the authority. Registering on other machines is allowed, so the same
    /// setup code can run everywhere, and has no effect there.
    /// C# can't infer <typeparamref name="T"/> from a method group: write
    /// <c>Register&lt;Interact&gt;(OnInteract)</c>. Register a method, not a lambda, or
    /// <see cref="Unregister{T}"/> can't find it again.
    /// </remarks>
    public interface IIntentHandlers
    {
        /// <summary>
        /// Registers the handler for intent type <typeparamref name="T"/>. There is exactly one
        /// handler per intent type: throws <see cref="System.InvalidOperationException"/> if one
        /// is already registered. An exception thrown by a handler is logged; it doesn't
        /// disconnect the sender.
        /// </summary>
        void Register<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable;

        /// <summary>Removes the handler if it is the registered one. Returns false otherwise.</summary>
        bool Unregister<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable;
    }
}
