using UnityEngine;

namespace CouchCat.Net
{
    /// <summary>
    /// Animator access that stays in sync. The network component on the prefab (Mirror's
    /// <c>NetworkAnimator</c>) syncs float, bool and int parameters by itself, so set those on
    /// <see cref="Animator"/> directly. Triggers are not synced that way: use this interface.
    /// </summary>
    /// <remarks>
    /// Rules: never call <c>Animator.SetTrigger</c> directly on a synced object, and only change
    /// the animator while <see cref="HasAnimatorAuthority"/> is true.
    /// </remarks>
    public interface IAnimatorSync
    {
        /// <summary>
        /// This machine drives the animator: the owner (client authority) or the authority
        /// (server authority). Always true in local play.
        /// </summary>
        bool HasAnimatorAuthority { get; }

        /// <summary>For SetFloat, SetBool and SetInteger, which sync automatically.</summary>
        Animator Animator { get; }

        /// <summary>Requires <see cref="HasAnimatorAuthority"/>: otherwise it logs an error and does nothing.</summary>
        void SetTrigger(string name);

        /// <summary>
        /// Same as <see cref="SetTrigger(string)"/>, with an id from <see cref="Animator.StringToHash"/>.
        /// Requires <see cref="HasAnimatorAuthority"/>: otherwise it logs an error and does nothing.
        /// </summary>
        void SetTrigger(int id);

        /// <summary>Requires <see cref="HasAnimatorAuthority"/>: otherwise it logs an error and does nothing.</summary>
        void ResetTrigger(string name);

        /// <summary>
        /// Same as <see cref="ResetTrigger(string)"/>, with an id from <see cref="Animator.StringToHash"/>.
        /// Requires <see cref="HasAnimatorAuthority"/>: otherwise it logs an error and does nothing.
        /// </summary>
        void ResetTrigger(int id);
    }
}
