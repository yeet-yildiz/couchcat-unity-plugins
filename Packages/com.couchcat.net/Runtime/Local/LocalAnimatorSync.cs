using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="IAnimatorSync"/> for couch play: triggers go straight to the <see cref="Animator"/>,
    /// and this machine always has animator authority.
    /// </summary>
    /// <remarks>Without an <see cref="Animator"/>, the trigger methods log an error naming the GameObject and do nothing.</remarks>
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

        public void SetTrigger(string name)
        {
            if (HasAnimator(nameof(SetTrigger))) Animator.SetTrigger(name);
        }

        public void SetTrigger(int id)
        {
            if (HasAnimator(nameof(SetTrigger))) Animator.SetTrigger(id);
        }

        public void ResetTrigger(string name)
        {
            if (HasAnimator(nameof(ResetTrigger))) Animator.ResetTrigger(name);
        }

        public void ResetTrigger(int id)
        {
            if (HasAnimator(nameof(ResetTrigger))) Animator.ResetTrigger(id);
        }

        private bool HasAnimator(string method)
        {
            if (Animator != null) return true;
            Debug.LogError($"{nameof(LocalAnimatorSync)}.{method} on {gameObject.name}: there is no Animator. Assign one, or add one to this GameObject.", this);
            return false;
        }

        private void Reset() => TryGetComponent(out animator);
    }
}
