namespace CouchCat.Net
{
    /// <summary>
    /// A clock every machine agrees on, within latency. Replaces <c>NetworkTime.time</c>.
    /// Use it for round timers and cooldowns that all players must see the same.
    /// </summary>
    public interface IGameClock
    {
        /// <summary>Seconds since the session started.</summary>
        double Time { get; }
    }
}
