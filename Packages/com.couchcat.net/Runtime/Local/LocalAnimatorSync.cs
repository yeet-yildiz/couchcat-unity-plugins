using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="IAnimatorSync"/> for couch play: triggers go straight to the <see cref="Animator"/>,
    /// and this machine always has animator authority.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LocalAnimatorSync : MonoBehaviour, IAnimatorSync
    {
        [Tooltip("Defaults to the Animator on this GameObject.")]
        [SerializeField] private Animator animator;

        public bool HasAnimatorAuthority => true;

        public Animator Animator
        {
            get
            {
                if (animator == null) TryGetComponent(out animator);
                return animator;
            }
        }

        public void SetTrigger(string name) => Animator.SetTrigger(name);
        public void SetTrigger(int id) => Animator.SetTrigger(id);
        public void ResetTrigger(string name) => Animator.ResetTrigger(name);
        public void ResetTrigger(int id) => Animator.ResetTrigger(id);

        private void Reset() => TryGetComponent(out animator);
    }
}
