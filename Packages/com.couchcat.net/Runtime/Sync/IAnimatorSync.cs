using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// Animator access that stays in sync. The network component on the prefab (Mirror's
    /// <c>NetworkAnimator</c>) syncs float, bool and int parameters by itself, so set those on
    /// <see cref="Animator"/> directly. Triggers are not synced that way: use this interface.
    /// </summary>
    /// <remarks>Rule: never call <c>Animator.SetTrigger</c> directly on a synced object.</remarks>
    public interface IAnimatorSync
    {
        /// <summary>For SetFloat, SetBool and SetInteger, which sync automatically.</summary>
        Animator Animator { get; }

        void SetTrigger(string name);

        /// <summary>Same as <see cref="SetTrigger(string)"/>, with an id from <see cref="Animator.StringToHash"/>.</summary>
        void SetTrigger(int id);

        void ResetTrigger(string name);

        void ResetTrigger(int id);
    }
}
