using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace CouchCat.Net
{
    /// <summary>
    /// The standard <see cref="INetObjectRegistry"/>. Has no network code, so the local and the
    /// Mirror implementations both use it.
    /// </summary>
    public sealed class NetObjectRegistry : INetObjectRegistry
    {
        private readonly List<INetObject> objects = new List<INetObject>();
        private readonly Dictionary<NetObjectId, INetObject> byId = new Dictionary<NetObjectId, INetObject>();
        private readonly ReadOnlyCollection<INetObject> view;

        public NetObjectRegistry() => view = objects.AsReadOnly();

        /// <inheritdoc/>
        /// <remarks>A live read-only view: it can't be cast back to a list and modified.</remarks>
        public IReadOnlyList<INetObject> Objects => view;

        public event Action<INetObject> ObjectAdded;
        public event Action<INetObject> ObjectRemoved;

        public bool TryGet(NetObjectId id, out INetObject netObject) => byId.TryGetValue(id, out netObject);

        public bool TryAdd(INetObject netObject)
        {
            if (netObject == null || !netObject.Id.IsValid || byId.ContainsKey(netObject.Id)) return false;
            byId.Add(netObject.Id, netObject);
            objects.Add(netObject);
            ObjectAdded?.Invoke(netObject);
            return true;
        }

        public bool Remove(INetObject netObject)
        {
            if (netObject == null || !byId.TryGetValue(netObject.Id, out var registered) || registered != netObject) return false;
            byId.Remove(netObject.Id);
            objects.Remove(netObject);
            ObjectRemoved?.Invoke(netObject);
            return true;
        }
    }
}
