using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="IMotionSync"/> for couch play: there's one copy of every object, so this machine
    /// always has movement authority and a teleport just moves the object.
    /// </summary>
    /// <remarks>
    /// <see cref="Teleport"/> handles a <see cref="CharacterController"/> (which would otherwise
    /// move the transform back on its next <c>Move</c>) and a 3D <see cref="Rigidbody"/> (whose
    /// physics position would otherwise lag, and smear when interpolating). <c>Rigidbody2D</c>
    /// isn't handled.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class LocalMotionSync : MonoBehaviour, IMotionSync
    {
        public bool HasMovementAuthority => true;

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (TryGetComponent(out CharacterController controller) && controller.enabled)
            {
                // An enabled controller keeps its own position and overwrites the transform.
                controller.enabled = false;
                transform.SetPositionAndRotation(position, rotation);
                controller.enabled = true;
                return;
            }

            transform.SetPositionAndRotation(position, rotation);
            if (TryGetComponent(out Rigidbody body))
            {
                // Setting position and rotation directly moves the body without interpolating.
                body.position = position;
                body.rotation = rotation;
                Physics.SyncTransforms();
            }
        }
    }
}
