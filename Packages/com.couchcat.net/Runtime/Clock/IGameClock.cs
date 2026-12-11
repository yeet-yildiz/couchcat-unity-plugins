namespace CouchCat.Net
{
    /// <summary>
    /// A clock every machine shares. Replaces <c>NetworkTime.time</c>.
    /// </summary>
    /// <remarks>
    /// Use it for round timers and cooldowns that all players must see the same: the authority
    /// stores an end time (<c>roundEnd = clock.Now + 30</c>) in replicated state, and every machine
    /// compares <c>clock.Now &gt;= roundEnd</c>.
    /// </remarks>
    public interface IGameClock
    {
        /// <summary>
        /// Seconds on the shared clock. Synchronised between machines within latency, with an
        /// arbitrary starting point: only differences between two values are meaningful. Not "time
        /// since the session started".
        /// <para>Real time: unaffected by <c>Time.timeScale</c>, so pausing couch play doesn't freeze
        /// timers that keep running online. Never goes backwards on one machine: when a client's
        /// estimate of the host clock is corrected downwards, the implementation holds the value
        /// until it catches up.</para>
        /// </summary>
        double Now { get; }
    }
}
