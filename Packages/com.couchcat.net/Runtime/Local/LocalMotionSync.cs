using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="IMotionSync"/> for couch play: there's one copy of every object, so this machine
    /// always has movement authority and a teleport just sets the transform.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalMotionSync : MonoBehaviour, IMotionSync
    {
        public bool HasMovementAuthority => true;

        public void Teleport(Vector3 position, Quaternion rotation) => transform.SetPositionAndRotation(position, rotation);
    }
}
