using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CouchCat.Core
{
    /// <summary>
    /// Console messages in one format, <c>[Tag] SIDE | message</c>, so the logs of two machines can be
    /// filtered and compared.
    /// </summary>
    /// <remarks>
    /// The tag names the system, such as <c>Net</c>. Works on any thread. To log an exception, use
    /// <see cref="Debug.LogException(System.Exception)"/>, which keeps its stack trace.
    /// </remarks>
    public static class Log
    {
        /// <summary>Define this symbol in Player Settings to compile <see cref="Verbose"/> calls in.</summary>
        public const string VerboseSymbol = "COUCHCAT_VERBOSE";

        private const string NoSide = "-";

        private static readonly HashSet<(string tag, string message)> LoggedOnce = new HashSet<(string, string)>();
        private static string side = NoSide;

        /// <summary>
        /// This machine's part in the session, such as <c>HOST</c> or <c>CLIENT</c>. Set by whoever runs
        /// the session. Null or empty resets it to <c>-</c>, for no session.
        /// </summary>
        public static string Side
        {
            get => side;
            set => side = string.IsNullOrEmpty(value) ? NoSide : value;
        }

        [HideInCallstack]
        public static void Info(string tag, string message) => Write(LogType.Log, tag, message);

        [HideInCallstack]
        public static void Warning(string tag, string message) => Write(LogType.Warning, tag, message);

        [HideInCallstack]
        public static void Error(string tag, string message) => Write(LogType.Error, tag, message);

        /// <summary>
        /// Logs a message the first time only, for problems that would repeat every frame. Repeats with
        /// the same tag and message do nothing and allocate nothing.
        /// </summary>
        /// <remarks>
        /// Pass a constant message. One with changing values in it is a new message each time: it is
        /// logged and remembered again.
        /// </remarks>
        [HideInCallstack]
        public static void Once(LogType type, string tag, string message)
        {
            lock (LoggedOnce)
            {
                if (!LoggedOnce.Add((tag, message))) return;
            }
            Write(type, tag, message);
        }

        /// <summary>
        /// Logs details that are only useful while debugging. Without <see cref="VerboseSymbol"/> the
        /// compiler removes the call and everything in its arguments, so it costs nothing.
        /// </summary>
        [HideInCallstack]
        [Conditional(VerboseSymbol)]
        public static void Verbose(string tag, string message) => Write(LogType.Log, tag, message);

        [HideInCallstack]
        private static void Write(LogType type, string tag, string message) =>
            Debug.unityLogger.Log(type, $"[{tag}] {side} | {message}");

        // Statics survive entering play mode when domain reload is off, so reset here.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            side = NoSide;
            lock (LoggedOnce) LoggedOnce.Clear();
        }
    }
}
