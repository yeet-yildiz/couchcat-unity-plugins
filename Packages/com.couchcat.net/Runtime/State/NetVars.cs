using System;
using System.Collections.Generic;

namespace CouchCat.Net
{
    /// <summary>
    /// A value that is the same on every machine. Replaces Mirror's <c>[SyncVar]</c> with a hook.
    /// </summary>
    /// <remarks>
    /// Players who join later receive the current value, but <see cref="Changed"/> isn't raised
    /// for it: read <see cref="Value"/> when you start, then listen for changes.
    /// </remarks>
    public interface IReadOnlyNetVar<T>
    {
        T Value { get; }

        /// <summary>Raised on every machine after the value changed, with (old, new).</summary>
        event Action<T, T> Changed;
    }

    /// <summary>A replicated value that the authority can change.</summary>
    public interface INetVar<T> : IReadOnlyNetVar<T>
    {
        /// <summary>
        /// Authority only: on other machines it logs an error and does nothing.
        /// Does nothing if the value is equal to the current one.
        /// </summary>
        void Set(T value);
    }

    /// <summary>
    /// A list that is the same on every machine. Replaces Mirror's <c>SyncList</c>.
    /// Iterate with <c>for</c>, not <c>foreach</c>, to avoid allocating.
    /// </summary>
    /// <remarks>
    /// Players who join later receive the current contents without events: read the list when you
    /// start, then listen for changes.
    /// </remarks>
    public interface IReadOnlyNetList<T> : IReadOnlyList<T>
    {
        /// <summary>Raised on every machine after an item was inserted, with (index, item).</summary>
        event Action<int, T> Added;

        /// <summary>Raised on every machine after an item was removed, with (index, item).</summary>
        event Action<int, T> Removed;

        /// <summary>Raised on every machine after an item was replaced, with (index, old, new).</summary>
        event Action<int, T, T> Replaced;

        /// <summary>Raised on every machine after the list was cleared.</summary>
        event Action Cleared;
    }

    /// <summary>
    /// A replicated list that the authority can change. Every method is authority only: on other
    /// machines it logs an error and does nothing.
    /// </summary>
    public interface INetList<T> : IReadOnlyNetList<T>
    {
        void Add(T item);
        void Insert(int index, T item);
        void RemoveAt(int index);
        void Set(int index, T item);
        void Clear();
    }
}
