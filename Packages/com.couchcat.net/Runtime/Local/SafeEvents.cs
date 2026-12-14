using System;
using UnityEngine;

namespace CouchCat.Net.Local
{
    /// <summary>
    /// Raises an event one subscriber at a time, so a subscriber that throws is logged and the
    /// rest still run, the same as <see cref="LocalMessaging"/> does for handlers.
    /// </summary>
    internal static class SafeEvents
    {
        public static void Raise(Action handlers)
        {
            if (handlers == null) return;
            foreach (var handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        public static void Raise<T>(Action<T> handlers, T arg)
        {
            if (handlers == null) return;
            foreach (var handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action<T>)handler)(arg);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }
    }
}
