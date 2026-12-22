using System;
using System.Collections.Generic;
using UnityEngine;

namespace CouchCat.Core
{
    /// <summary>Why a session is torn down on this machine.</summary>
    public enum TeardownReason
    {
        /// <summary>The session is over.</summary>
        Ended,

        /// <summary>The session continues on another machine, its successor. Only this machine's part of it ends.</summary>
        Migrating,
    }

    /// <summary>When a <see cref="Teardown"/> step runs.</summary>
    public enum RunOn
    {
        /// <summary>
        /// Only when the session is over, for what ends it for everyone, such as paying out rewards or
        /// deleting its save. Skipped on <see cref="TeardownReason.Migrating"/>.
        /// </summary>
        Ended,

        /// <summary>For every reason. For what belongs to this machine, such as subscriptions, objects and buffers.</summary>
        Always,
    }

    /// <summary>The cleanup of one session. Systems add their steps while it runs, and the session runs them once when it ends.</summary>
    /// <remarks>
    /// <para>Steps run in reverse order: what was set up last, and may rely on the rest, goes first. A
    /// step that throws is logged, and the others still run. A combined delegate (<c>a + b</c>) is one step.</para>
    /// <para>Create a new one for every session, and keep it until the next session starts. A session must
    /// run its teardown and change its own state before it raises its "stopped" event. A handler of that
    /// event can then start the next session at once, and the old cleanup can't touch it.</para>
    /// <para>Main thread only.</para>
    /// </remarks>
    public sealed class Teardown
    {
        private readonly Stack<(Action step, RunOn runOn)> steps = new Stack<(Action, RunOn)>();
        private TeardownReason reason;

        /// <param name="generation">The number of the session this belongs to.</param>
        public Teardown(int generation) => Generation = generation;

        /// <summary>
        /// The number of the session this belongs to. Work that can outlive its session, such as a
        /// download, remembers the number. Its session is over once the session's current teardown has
        /// another number, or <see cref="HasStarted"/> is true.
        /// </summary>
        public int Generation { get; }

        /// <summary>True from the moment <see cref="Run"/> is called.</summary>
        public bool HasStarted { get; private set; }

        /// <summary>
        /// Adds a step. If the teardown has already started, the step runs now (or is skipped, if it
        /// isn't for this reason), so what a late caller set up is still cleaned up.
        /// </summary>
        public void Add(RunOn runOn, Action step)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));
            if (HasStarted) RunStep(step, runOn);
            else steps.Push((step, runOn));
        }

        /// <summary>Runs the steps for <paramref name="reason"/>. Only the first call does anything, so a step may end the session again.</summary>
        public void Run(TeardownReason reason)
        {
            if (HasStarted) return;
            HasStarted = true;
            this.reason = reason;
            while (steps.Count > 0)
            {
                var (step, runOn) = steps.Pop();
                RunStep(step, runOn);
            }
        }

        private void RunStep(Action step, RunOn runOn)
        {
            if (runOn == RunOn.Ended && reason != TeardownReason.Ended) return;
            try
            {
                step();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
