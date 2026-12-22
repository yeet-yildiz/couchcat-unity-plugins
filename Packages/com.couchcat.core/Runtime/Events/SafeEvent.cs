using System;
using UnityEngine;

namespace CouchCat.Core
{
    /// <summary>
    /// The backing store of an event whose subscribers can't break each other: one that throws is
    /// logged, and the rest still run.
    /// </summary>
    /// <remarks>
    /// <para>Keep it private and expose a normal C# event, so only the owner can raise it:</para>
    /// <code>
    /// private readonly SafeEvent&lt;Player&gt; joined = new SafeEvent&lt;Player&gt;();
    /// public event Action&lt;Player&gt; Joined { add => joined.Add(value); remove => joined.Remove(value); }
    /// </code>
    /// <para>Subscribing works like on a C# event: the same handler can be added twice, removing it
    /// takes away the last one, and null is ignored. <c>Invoke</c> calls the subscribers there were
    /// when it started, in order. One that is added meanwhile is first called by the next Invoke, and
    /// one that is removed meanwhile is still called by this one.</para>
    /// <para><c>Invoke</c> allocates nothing. Subscribing and unsubscribing do: they copy the list of
    /// subscribers. Main thread only.</para>
    /// </remarks>
    public sealed class SafeEvent
    {
        private Action[] handlers = Array.Empty<Action>();

        public void Add(Action handler) => handlers = Handlers.Add(handlers, handler);
        public void Remove(Action handler) => handlers = Handlers.Remove(handlers, handler);

        public void Invoke()
        {
            foreach (var handler in handlers)
            {
                try
                {
                    handler();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }
    }

    /// <inheritdoc cref="SafeEvent"/>
    public sealed class SafeEvent<T>
    {
        private Action<T>[] handlers = Array.Empty<Action<T>>();

        public void Add(Action<T> handler) => handlers = Handlers.Add(handlers, handler);
        public void Remove(Action<T> handler) => handlers = Handlers.Remove(handlers, handler);

        public void Invoke(T arg)
        {
            foreach (var handler in handlers)
            {
                try
                {
                    handler(arg);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }
    }

    /// <inheritdoc cref="SafeEvent"/>
    public sealed class SafeEvent<T1, T2>
    {
        private Action<T1, T2>[] handlers = Array.Empty<Action<T1, T2>>();

        public void Add(Action<T1, T2> handler) => handlers = Handlers.Add(handlers, handler);
        public void Remove(Action<T1, T2> handler) => handlers = Handlers.Remove(handlers, handler);

        public void Invoke(T1 arg1, T2 arg2)
        {
            foreach (var handler in handlers)
            {
                try
                {
                    handler(arg1, arg2);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }
    }

    /// <inheritdoc cref="SafeEvent"/>
    public sealed class SafeEvent<T1, T2, T3>
    {
        private Action<T1, T2, T3>[] handlers = Array.Empty<Action<T1, T2, T3>>();

        public void Add(Action<T1, T2, T3> handler) => handlers = Handlers.Add(handlers, handler);
        public void Remove(Action<T1, T2, T3> handler) => handlers = Handlers.Remove(handlers, handler);

        public void Invoke(T1 arg1, T2 arg2, T3 arg3)
        {
            foreach (var handler in handlers)
            {
                try
                {
                    handler(arg1, arg2, arg3);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }
    }

    /// <summary>
    /// Copy-on-write lists of subscribers. A list is never changed once it is in use, so an Invoke
    /// can walk it while subscribers come and go.
    /// </summary>
    internal static class Handlers
    {
        public static T[] Add<T>(T[] handlers, T handler) where T : Delegate
        {
            if (handler == null) return handlers;
            var added = Split(handler);
            var result = new T[handlers.Length + added.Length];
            handlers.CopyTo(result, 0);
            for (int i = 0; i < added.Length; i++) result[handlers.Length + i] = (T)added[i];
            return result;
        }

        public static T[] Remove<T>(T[] handlers, T handler) where T : Delegate
        {
            if (handler == null) return handlers;
            var removed = Split(handler);
            for (int start = handlers.Length - removed.Length; start >= 0; start--)
            {
                if (!Matches(handlers, start, removed)) continue;
                if (handlers.Length == removed.Length) return Array.Empty<T>();
                var result = new T[handlers.Length - removed.Length];
                Array.Copy(handlers, result, start);
                Array.Copy(handlers, start + removed.Length, result, start, result.Length - start);
                return result;
            }
            return handlers;
        }

        // A combined delegate (a + b) is stored as its parts. Kept whole, a throwing a would stop b.
        private static Delegate[] Split(Delegate handler) => handler.GetInvocationList();

        private static bool Matches<T>(T[] handlers, int start, Delegate[] expected) where T : Delegate
        {
            for (int i = 0; i < expected.Length; i++)
                if (!handlers[start + i].Equals(expected[i])) return false;
            return true;
        }
    }
}
