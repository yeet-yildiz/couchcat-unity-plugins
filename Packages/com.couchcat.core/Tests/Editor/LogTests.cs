using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints; // AllocatingGCMemory() extension on Is.Not
using Is = UnityEngine.TestTools.Constraints.Is;

namespace CouchCat.Core.Tests
{
    public class LogTests
    {
        [SetUp]
        public void SetUp() => ResetStatics();

        [TearDown]
        public void TearDown()
        {
            LogAssert.NoUnexpectedReceived();
            ResetStatics();
        }

        private static MethodInfo Reset => typeof(Log).GetMethod("ResetStatics", BindingFlags.NonPublic | BindingFlags.Static);
        private static void ResetStatics() => Reset.Invoke(null, null);

        [Test]
        public void Messages_HaveTheTagAndTheSide()
        {
            Log.Side = "HOST";
            LogAssert.Expect(LogType.Log, "[Net] HOST | started");
            Log.Info("Net", "started");
            LogAssert.Expect(LogType.Warning, "[Net] HOST | slow");
            Log.Warning("Net", "slow");
            LogAssert.Expect(LogType.Error, "[Net] HOST | failed {0} {\"a\":1}");
            Log.Error("Net", "failed {0} {\"a\":1}"); // braces are text, not a format
        }

        [Test]
        public void TheSide_IsADash_WithoutASession()
        {
            Assert.AreEqual("-", Log.Side);
            foreach (string none in new[] { null, "" })
            {
                Log.Side = "HOST";
                Log.Side = none;
                Assert.AreEqual("-", Log.Side);
            }
            LogAssert.Expect(LogType.Log, "[Net] - | idle");
            Log.Info("Net", "idle");
        }

        [Test]
        public void Once_LogsEachTagAndMessageOnce()
        {
            LogAssert.Expect(LogType.Warning, "[A] - | x");
            Log.Once(LogType.Warning, "A", "x");
            Log.Once(LogType.Warning, "A", "x");
            Log.Once(LogType.Error, "A", new string('x', 1)); // equal text, not the same object

            LogAssert.Expect(LogType.Error, "[B] - | x");
            Log.Once(LogType.Error, "B", "x");
            LogAssert.Expect(LogType.Log, "[A] - | y");
            Log.Once(LogType.Log, "A", "y");
        }

        [Test]
        public void Once_DoesNotAllocateAfterTheFirstCall()
        {
            LogAssert.Expect(LogType.Warning, "[A] - | x");
            TestDelegate code = () => Log.Once(LogType.Warning, "A", "x");
            code();
            code(); // the first repeat can JIT
            Assert.That(code, Is.Not.AllocatingGCMemory());
        }

        /// <summary>Counts instead of logging, so the threads spend their time in <see cref="Log"/>.</summary>
        private sealed class CountingHandler : ILogHandler
        {
            public int Count;
            public void LogFormat(LogType type, UnityEngine.Object context, string format, params object[] args) => Interlocked.Increment(ref Count);
            public void LogException(Exception exception, UnityEngine.Object context) => Interlocked.Increment(ref Count);
        }

        [Test]
        public void Once_LogsOnce_AlsoFromSeveralThreads()
        {
            var messages = new string[20_000];
            for (int i = 0; i < messages.Length; i++) messages[i] = "message " + i;
            var counting = new CountingHandler();
            int failed = 0;
            var threads = new Thread[4];
            using var start = new Barrier(threads.Length);
            for (int i = 0; i < threads.Length; i++)
            {
                threads[i] = new Thread(() =>
                {
                    try
                    {
                        start.SignalAndWait();
                        foreach (string message in messages) Log.Once(LogType.Log, "A", message);
                    }
                    catch (Exception)
                    {
                        Interlocked.Increment(ref failed);
                    }
                });
            }

            var original = Debug.unityLogger.logHandler;
            Debug.unityLogger.logHandler = counting;
            try
            {
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
            }
            finally
            {
                Debug.unityLogger.logHandler = original;
            }
            Assert.AreEqual((0, messages.Length), (failed, counting.Count));
        }

        [Test]
        public void EnteringPlayMode_ResetsTheSideAndOnce()
        {
            var attribute = Reset.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
            Assert.AreEqual(RuntimeInitializeLoadType.SubsystemRegistration, attribute.loadType);

            Log.Side = "HOST";
            LogAssert.Expect(LogType.Log, "[A] HOST | x");
            Log.Once(LogType.Log, "A", "x");

            ResetStatics();
            Assert.AreEqual("-", Log.Side);
            LogAssert.Expect(LogType.Log, "[A] - | x");
            Log.Once(LogType.Log, "A", "x");
        }
    }
}
