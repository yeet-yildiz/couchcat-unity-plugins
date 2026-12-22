using System.Reflection;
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
            LogAssert.Expect(LogType.Error, "[Net] HOST | failed");
            Log.Error("Net", "failed");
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
