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
        /// Seconds on the shared clock. Monotonic and synchronised between machines within
        /// latency, with an arbitrary starting point: only differences between two values are
        /// meaningful. Not "time since the session started".
        /// </summary>
        double Now { get; }
    }
}
