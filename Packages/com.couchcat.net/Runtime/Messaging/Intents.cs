namespace CouchCat.Net
{
    /// <summary>
    /// A request from a player to the authority ("interact with door #12", "drop item").
    /// Replaces Mirror's <c>[Command]</c>. Implement on a struct.
    /// </summary>
    public interface IIntent { }

    /// <summary>Handles one intent type on the authority.</summary>
    /// <param name="from">The sending player. When networked, set by the authority from the connection, never trusted from the client.</param>
    public delegate void IntentHandler<T>(IGamePlayer from, in T intent)
        where T : struct, IIntent, INetSerializable;

    /// <summary>Sends intents to the authority. Used on every machine.</summary>
    public interface IIntentSink
    {
        /// <summary>
        /// Sends <paramref name="intent"/> to the authority, where the registered
        /// <see cref="IntentHandler{T}"/> runs. Game logic lives in that handler and exists once.
        /// </summary>
        /// <param name="from">A player that is local to this machine.</param>
        /// <remarks>Generic with a struct constraint, so the intent is never boxed.</remarks>
        void Send<T>(IGamePlayer from, in T intent) where T : struct, IIntent, INetSerializable;
    }

    /// <summary>Where the authority registers what each intent does.</summary>
    public interface IIntentHandlers
    {
        /// <summary>
        /// Registers the handler for intent type <typeparamref name="T"/>. There is exactly one
        /// handler per intent type: throws <see cref="System.InvalidOperationException"/> if one is already registered.
        /// </summary>
        void Register<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable;

        /// <summary>Removes the handler if it is the registered one. Returns false otherwise.</summary>
        bool Unregister<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable;
    }
}
