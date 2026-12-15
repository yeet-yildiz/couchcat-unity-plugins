using System;
using UnityEngine;

namespace CouchCat.Net.Tests
{
    /// <summary>
    /// An INetObject that isn't <see cref="NetObject"/>, which spawners and the SpawnablePrefabs
    /// check reject. Lives in a non-editor test assembly because Unity can't attach MonoBehaviours
    /// from editor-only assemblies.
    /// </summary>
    public sealed class FakeNetObject : MonoBehaviour, INetObject
    {
        public NetObjectId Id => NetObjectId.None;
        public GameObject GameObject => gameObject;
        public PlayerId OwnerId => PlayerId.None;
        public bool IsOwnedLocally => false;
        public event Action<INetObject> OwnerChanged { add { } remove { } }
    }
}
