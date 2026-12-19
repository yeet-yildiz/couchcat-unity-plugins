using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// <see cref="IGameClock"/> for couch play: <see cref="Time.unscaledTimeAsDouble"/>, so pausing
    /// with <c>Time.timeScale</c> doesn't freeze timers that keep running online.
    /// </summary>
    public sealed class LocalClock : IGameClock
    {
        public double Now => Time.unscaledTimeAsDouble; // time-source: couch play has no network clock, real time by design
    }
}
