using System;
using System.Collections;
using System.Collections.Generic;
using CouchCat.Core;
using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="INetVar{T}"/> for couch play: a plain value. Changes are authority only, as online,
    /// and <see cref="Changed"/> is raised before <see cref="Set"/> returns.
    /// </summary>
    public sealed class LocalNetVar<T> : INetVar<T>
    {
        private readonly IGameSession session;
        private readonly IEqualityComparer<T> comparer;
        private readonly SafeEvent<T, T> changed = new SafeEvent<T, T>();

        /// <param name="comparer">Decides whether <see cref="Set"/> changes anything. Defaults to <see cref="EqualityComparer{T}.Default"/>.</param>
        public LocalNetVar(IGameSession session, T initialValue = default, IEqualityComparer<T> comparer = null)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.comparer = comparer ?? EqualityComparer<T>.Default;
            Value = initialValue;
        }

        public T Value { get; private set; }

        public event Action<T, T> Changed { add => changed.Add(value); remove => changed.Remove(value); }

        public void Set(T value)
        {
            if (!session.IsAuthority)
            {
                Log.Error(NetLog.Tag, $"{nameof(LocalNetVar<T>)}<{typeof(T).Name}>.Set: only the authority can change replicated state.");
                return;
            }
            if (comparer.Equals(Value, value)) return;
            var old = Value;
            Value = value;
            changed.Invoke(old, value);
        }
    }

    /// <summary>
    /// <see cref="INetList{T}"/> for couch play: a plain list. Changes are authority only, as online,
    /// and events are raised before the changing call returns. A bad index throws, as with
    /// <see cref="List{T}"/>.
    /// </summary>
    public sealed class LocalNetList<T> : INetList<T>
    {
        private readonly IGameSession session;
        private readonly List<T> items = new List<T>();
        private readonly SafeEvent<int, T> added = new SafeEvent<int, T>();
        private readonly SafeEvent<int, T> removed = new SafeEvent<int, T>();
        private readonly SafeEvent<int, T, T> replaced = new SafeEvent<int, T, T>();
        private readonly SafeEvent cleared = new SafeEvent();

        public LocalNetList(IGameSession session)
        {
            this.session = session ?? throw new ArgumentNullException(nameof(session));
        }

        public int Count => items.Count;
        public T this[int index] => items[index];

        public event Action<int, T> Added { add => added.Add(value); remove => added.Remove(value); }
        public event Action<int, T> Removed { add => removed.Add(value); remove => removed.Remove(value); }
        public event Action<int, T, T> Replaced { add => replaced.Add(value); remove => replaced.Remove(value); }
        public event Action Cleared { add => cleared.Add(value); remove => cleared.Remove(value); }

        public void Add(T item)
        {
            if (!CheckAuthority(nameof(Add))) return;
            items.Add(item);
            added.Invoke(items.Count - 1, item);
        }

        public void Insert(int index, T item)
        {
            if (!CheckAuthority(nameof(Insert))) return;
            items.Insert(index, item);
            added.Invoke(index, item);
        }

        public void RemoveAt(int index)
        {
            if (!CheckAuthority(nameof(RemoveAt))) return;
            var item = items[index];
            items.RemoveAt(index);
            removed.Invoke(index, item);
        }

        public void Set(int index, T item)
        {
            if (!CheckAuthority(nameof(Set))) return;
            var old = items[index];
            items[index] = item;
            replaced.Invoke(index, old, item);
        }

        public void Clear()
        {
            if (!CheckAuthority(nameof(Clear))) return;
            items.Clear();
            cleared.Invoke();
        }

        /// <summary>Doesn't allocate when used on this type directly. Through the interface, it boxes.</summary>
        public List<T>.Enumerator GetEnumerator() => items.GetEnumerator();
        IEnumerator<T> IEnumerable<T>.GetEnumerator() => items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

        private bool CheckAuthority(string method)
        {
            if (session.IsAuthority) return true;
            Log.Error(NetLog.Tag, $"{nameof(LocalNetList<T>)}<{typeof(T).Name}>.{method}: only the authority can change replicated state.");
            return false;
        }
    }
}
