namespace CouchCat.Core
{
    /// <summary>
    /// Stops a method from running again while it is still running, for example because a subscriber
    /// it called calls it back.
    /// </summary>
    /// <remarks>
    /// <code>
    /// private readonly ReentrancyGuard dispatching = new ReentrancyGuard();
    ///
    /// public void Dispatch()
    /// {
    ///     if (!dispatching.TryEnter(out var scope)) return; // or log an error: the caller decides
    ///     using (scope)
    ///     {
    ///         ...
    ///     }
    /// }
    /// </code>
    /// <para>The <c>using</c> matters: it lets go of the guard when the method returns early or
    /// throws. Allocates nothing. It is not a lock: main thread only.</para>
    /// </remarks>
    public sealed class ReentrancyGuard
    {
        private uint entry;

        /// <summary>True from a successful <see cref="TryEnter"/> until its scope is disposed.</summary>
        public bool IsEntered { get; private set; }

        /// <summary>Returns false, and a scope that does nothing, if the guard is already entered.</summary>
        public bool TryEnter(out Scope scope)
        {
            if (IsEntered)
            {
                scope = default;
                return false;
            }
            IsEntered = true;
            entry = unchecked(entry + 1);
            scope = new Scope(this, entry);
            return true;
        }

        /// <summary>Lets go of the guard when disposed. Disposing it again does nothing, even if the guard was entered anew.</summary>
        public readonly ref struct Scope
        {
            private readonly ReentrancyGuard guard;
            private readonly uint entry;

            internal Scope(ReentrancyGuard guard, uint entry)
            {
                this.guard = guard;
                this.entry = entry;
            }

            public void Dispose()
            {
                if (guard != null && guard.entry == entry) guard.IsEntered = false;
            }
        }
    }
}
