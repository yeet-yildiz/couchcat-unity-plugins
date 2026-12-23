using System;
using System.Collections.Generic;
using CouchCat.Core;
using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// Intents and messages for couch play: <see cref="IIntentSink"/>, <see cref="IIntentHandlers"/>
    /// and <see cref="IMessageBus"/> on one queue, so everything is delivered in send order.
    /// </summary>
    /// <remarks>
    /// <para>Nothing runs inside a Send call. Sends are queued, and <see cref="Dispatch"/> runs the
    /// handlers. Something must call <see cref="Dispatch"/> once per frame.</para>
    /// <para>Before a handler runs, the sender (intents) or target (<see cref="SendTo{T}"/>) is
    /// looked up again by <see cref="PlayerId"/>, and the item is dropped if that player is gone,
    /// the same as online.</para>
    /// <para>In the Editor and in development builds, every intent and message is serialized and
    /// read back when it is sent, and the handlers get the copy. A non-finite value, or a
    /// <see cref="INetSerializable.Deserialize"/> that doesn't read back what
    /// <see cref="INetSerializable.Serialize"/> wrote, then fails in couch play instead of only
    /// online: the Send call logs an error and sends nothing. So does any other exception thrown by
    /// <see cref="INetSerializable.Serialize"/> or <see cref="INetSerializable.Deserialize"/>.
    /// Release builds skip this.</para>
    /// <para>When the session is left, everything still queued is dropped, before
    /// <see cref="IGameSession.Stopped"/> is raised.</para>
    /// <para>A handler that calls <see cref="Dispatch"/> gets a warning and nothing else: the
    /// outer call is already delivering everything that was queued.</para>
    /// </remarks>
    public sealed class LocalMessaging : IIntentSink, IIntentHandlers, IMessageBus, IDisposable
    {
        private readonly LocalSession session;
        private readonly IReadOnlyPlayerRegistry players;
        private readonly IReadOnlyLocalPlayerRegistry localPlayers;

        private readonly Dictionary<Type, Channel> intentChannels = new Dictionary<Type, Channel>();
        private readonly Dictionary<Type, Channel> messageChannels = new Dictionary<Type, Channel>();
        private readonly Queue<Channel> order = new Queue<Channel>();
        private readonly NetBufferWriter writer = new NetBufferWriter();
        private readonly NetBufferReader reader = new NetBufferReader();
        private readonly ReentrancyGuard dispatching = new ReentrancyGuard();

        public LocalMessaging(LocalSession session, IReadOnlyPlayerRegistry players, IReadOnlyLocalPlayerRegistry localPlayers)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.players = players ?? throw new ArgumentNullException(nameof(players));
            this.localPlayers = localPlayers ?? throw new ArgumentNullException(nameof(localPlayers));
            session.Ended += DropQueued;
        }

        /// <summary>
        /// Serialize and read back every intent and message when it is sent. On in the Editor and
        /// in development builds, off in release builds.
        /// </summary>
        internal bool RoundTrip { get; set; } =
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            true;
#else
            false;
#endif

        /// <summary>Intents and messages waiting for <see cref="Dispatch"/>.</summary>
        public int QueuedCount => order.Count;

        /// <summary>
        /// Runs the handlers for everything queued before this call, in send order. Anything sent by
        /// those handlers waits for the next call, as it would wait for the network online.
        /// </summary>
        public void Dispatch()
        {
            if (!dispatching.TryEnter(out var scope))
            {
                Log.Warning(NetLog.Tag, $"{nameof(LocalMessaging)}.{nameof(Dispatch)} was called from a handler. Ignored: the dispatch in progress delivers everything queued before it.");
                return;
            }
            using (scope)
            {
                // A handler may leave the session, which empties the queue, and start another. What is sent
                // in the new session waits for the next call.
                var teardown = session.Teardown;
                for (int count = order.Count; count > 0 && order.Count > 0 && session.Teardown == teardown; count--)
                    order.Dequeue().DispatchNext(this);
            }
        }

        public void Dispose()
        {
            session.Ended -= DropQueued;
            writer.Dispose();
            reader.Dispose();
        }

        // ---- Intents ----

        public void Send<T>(IGamePlayer from, in T intent) where T : struct, IIntent, INetSerializable
        {
            if (from == null || !localPlayers.IsLocal(from))
            {
                Log.Error(NetLog.Tag, $"Didn't send intent {typeof(T).Name}: the sender isn't a local player on this machine.");
                return;
            }
            if (!session.IsActive)
            {
                Log.Error(NetLog.Tag, $"Didn't send intent {typeof(T).Name}: no session is running.");
                return;
            }
            var copy = intent;
            if (RoundTrip && !TryRoundTrip(ref copy, "intent")) return;
            var channel = IntentChannel<T>();
            channel.Queue.Enqueue((from.Id, copy));
            order.Enqueue(channel);
        }

        public void Register<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            var channel = IntentChannel<T>();
            if (channel.Handler != null)
                throw new InvalidOperationException($"Intent {typeof(T).Name} already has a handler. There is exactly one per intent type.");
            channel.Handler = handler;
        }

        public bool Unregister<T>(IntentHandler<T> handler) where T : struct, IIntent, INetSerializable
        {
            if (handler == null || !intentChannels.TryGetValue(typeof(T), out var found)) return false;
            var channel = (IntentQueue<T>)found;
            if (channel.Handler != handler) return false;
            channel.Handler = null;
            return true;
        }

        private void Deliver<T>(IntentQueue<T> channel, PlayerId fromId, in T intent) where T : struct, IIntent, INetSerializable
        {
            if (!session.IsAuthority || !players.TryGet(fromId, out var from)) return; // sender left: dropped
            var handler = channel.Handler;
            if (handler == null)
            {
                Log.Warning(NetLog.Tag, $"Intent {typeof(T).Name} has no handler registered. Dropped.");
                return;
            }
            try
            {
                handler(from, in intent);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        // ---- Messages ----

        public void SendToAll<T>(in T message) where T : struct, IMessage, INetSerializable
        {
            if (!CheckAuthority<T>(nameof(SendToAll))) return;
            Enqueue(PlayerId.None, message);
        }

        public void SendTo<T>(IGamePlayer target, in T message) where T : struct, IMessage, INetSerializable
        {
            if (!CheckAuthority<T>(nameof(SendTo)) || !CheckRegistered<T>(target, nameof(SendTo), "target")) return;
            Enqueue(target.Id, message); // a target with no local player here (a bot) is dropped on delivery
        }

        public void SendToAllExcept<T>(IGamePlayer except, in T message) where T : struct, IMessage, INetSerializable
        {
            if (!CheckAuthority<T>(nameof(SendToAllExcept)) || !CheckRegistered<T>(except, nameof(SendToAllExcept), "excepted player")) return;
            if (localPlayers.IsLocal(except))
            {
                // This machine is the excepted one, and it's the only machine. Still round-trip, so
                // serialization bugs show up regardless of who is excepted.
                var copy = message;
                if (RoundTrip) TryRoundTrip(ref copy, "message");
                return;
            }
            Enqueue(PlayerId.None, message);
        }

        public void Subscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            var channel = MessageChannel<T>();
            var old = channel.Handlers;
            var handlers = new MessageHandler<T>[old.Length + 1];
            Array.Copy(old, handlers, old.Length);
            handlers[old.Length] = handler;
            channel.Handlers = handlers; // copy on write: a dispatch in progress keeps its array
        }

        public bool Unsubscribe<T>(MessageHandler<T> handler) where T : struct, IMessage, INetSerializable
        {
            if (handler == null || !messageChannels.TryGetValue(typeof(T), out var found)) return false;
            var channel = (MessageQueue<T>)found;
            var old = channel.Handlers;
            int index = Array.LastIndexOf(old, handler); // like event -=, removes the last match
            if (index < 0) return false;
            var handlers = new MessageHandler<T>[old.Length - 1];
            Array.Copy(old, 0, handlers, 0, index);
            Array.Copy(old, index + 1, handlers, index, old.Length - index - 1);
            channel.Handlers = handlers;
            return true;
        }

        private void Enqueue<T>(PlayerId target, in T message) where T : struct, IMessage, INetSerializable
        {
            var copy = message;
            if (RoundTrip && !TryRoundTrip(ref copy, "message")) return;
            var channel = MessageChannel<T>();
            channel.Queue.Enqueue((target, copy));
            order.Enqueue(channel);
        }

        private void Deliver<T>(MessageQueue<T> channel, PlayerId targetId, in T message) where T : struct, IMessage, INetSerializable
        {
            IGamePlayer target = null;
            if (targetId.IsValid && (!players.TryGet(targetId, out target) || !localPlayers.IsLocal(target)))
                return; // target is no longer a local player here: dropped

            var handlers = channel.Handlers;
            for (int i = 0; i < handlers.Length; i++)
            {
                try
                {
                    handlers[i](in message, target);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        private bool CheckAuthority<T>(string method)
        {
            if (session.IsAuthority) return true;
            Log.Error(NetLog.Tag, $"{method}<{typeof(T).Name}>: only the authority can send messages.");
            return false;
        }

        private bool CheckRegistered<T>(IGamePlayer player, string method, string role)
        {
            if (player != null && players.TryGet(player.Id, out var registered) && registered == player) return true;
            Log.Error(NetLog.Tag, $"{method}<{typeof(T).Name}>: the {role} isn't a registered player.");
            return false;
        }

        // ---- Shared ----

        private bool TryRoundTrip<T>(ref T value, string kind) where T : struct, INetSerializable
        {
            writer.Reset();
            try
            {
                value.Serialize(writer);
            }
            catch (NetWriteException e)
            {
                Log.Error(NetLog.Tag, $"Didn't send {kind} {typeof(T).FullName}: {e.Message}");
                return false;
            }
            catch (Exception e)
            {
                Log.Error(NetLog.Tag, $"Didn't send {kind} {typeof(T).FullName}: Serialize threw {e.GetType().Name}: {e.Message}");
                return false;
            }

            reader.Reset(writer.Written);
            var copy = default(T);
            try
            {
                copy.Deserialize(reader);
                if (reader.Remaining != 0)
                    throw new NetReadException($"{reader.Remaining} bytes were written but not read.");
            }
            catch (NetReadException e)
            {
                Log.Error(NetLog.Tag, $"Didn't send {kind} {typeof(T).FullName}: Deserialize doesn't read back what Serialize wrote. {e.Message}");
                return false;
            }
            catch (Exception e)
            {
                Log.Error(NetLog.Tag, $"Didn't send {kind} {typeof(T).FullName}: Deserialize threw {e.GetType().Name}: {e.Message}");
                return false;
            }
            value = copy;
            return true;
        }

        private void DropQueued()
        {
            order.Clear();
            foreach (var channel in intentChannels.Values) channel.Clear();
            foreach (var channel in messageChannels.Values) channel.Clear();
        }

        private IntentQueue<T> IntentChannel<T>() where T : struct, IIntent, INetSerializable
        {
            if (intentChannels.TryGetValue(typeof(T), out var found)) return (IntentQueue<T>)found;
            var channel = new IntentQueue<T>();
            intentChannels.Add(typeof(T), channel);
            return channel;
        }

        private MessageQueue<T> MessageChannel<T>() where T : struct, IMessage, INetSerializable
        {
            if (messageChannels.TryGetValue(typeof(T), out var found)) return (MessageQueue<T>)found;
            var channel = new MessageQueue<T>();
            messageChannels.Add(typeof(T), channel);
            return channel;
        }

        // One queue per type keeps the structs unboxed; `order` records which queue goes next.
        private abstract class Channel
        {
            public abstract void DispatchNext(LocalMessaging owner);
            public abstract void Clear();
        }

        private sealed class IntentQueue<T> : Channel where T : struct, IIntent, INetSerializable
        {
            public readonly Queue<(PlayerId from, T intent)> Queue = new Queue<(PlayerId, T)>();
            public IntentHandler<T> Handler;

            public override void DispatchNext(LocalMessaging owner)
            {
                var (from, intent) = Queue.Dequeue();
                owner.Deliver(this, from, in intent);
            }

            public override void Clear() => Queue.Clear();
        }

        private sealed class MessageQueue<T> : Channel where T : struct, IMessage, INetSerializable
        {
            public readonly Queue<(PlayerId target, T message)> Queue = new Queue<(PlayerId, T)>();
            public MessageHandler<T>[] Handlers = Array.Empty<MessageHandler<T>>();

            public override void DispatchNext(LocalMessaging owner)
            {
                var (target, message) = Queue.Dequeue();
                owner.Deliver(this, target, in message);
            }

            public override void Clear() => Queue.Clear();
        }
    }
}
