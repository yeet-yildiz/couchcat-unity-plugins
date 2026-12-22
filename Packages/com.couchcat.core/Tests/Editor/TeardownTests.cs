using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Core.Tests
{
    public class TeardownTests
    {
        private Teardown teardown;
        private string ran;

        [SetUp]
        public void SetUp()
        {
            teardown = new Teardown(generation: 7);
            ran = "";
        }

        private void Add(RunOn runOn, string name) => teardown.Add(runOn, () => ran += name);

        [Test]
        public void Ended_RunsEveryStep_LastAddedFirst()
        {
            Add(RunOn.Always, "a");
            Add(RunOn.Ended, "b");
            Add(RunOn.Always, "c");
            teardown.Run(TeardownReason.Ended);
            Assert.AreEqual("cba", ran);
        }

        [Test]
        public void Migrating_SkipsTheStepsForEnded()
        {
            Add(RunOn.Always, "a");
            Add(RunOn.Ended, "b");
            Add(RunOn.Always, "c");
            teardown.Run(TeardownReason.Migrating);
            Assert.AreEqual("ca", ran);

            teardown.Run(TeardownReason.Ended); // the skipped step belongs to the successor now
            Assert.AreEqual("ca", ran);
        }

        [Test]
        public void AStepThatThrows_IsLogged_AndTheOthersStillRun()
        {
            Add(RunOn.Always, "a");
            teardown.Add(RunOn.Always, () => throw new InvalidOperationException("step failed"));
            Add(RunOn.Always, "c");
            LogAssert.Expect(LogType.Exception, new Regex("step failed"));
            teardown.Run(TeardownReason.Ended);
            Assert.AreEqual("ca", ran);
        }

        [Test]
        public void Run_DoesNothingTheSecondTime_AlsoFromAStep()
        {
            Add(RunOn.Always, "a");
            teardown.Add(RunOn.Always, () =>
            {
                Assert.IsTrue(teardown.HasStarted);
                teardown.Run(TeardownReason.Ended);
                ran += "b";
            });
            Assert.IsFalse(teardown.HasStarted);
            teardown.Run(TeardownReason.Ended);
            teardown.Run(TeardownReason.Ended);
            Assert.AreEqual("ba", ran);
        }

        [Test]
        public void AStepAddedTooLate_RunsAtOnce_IfItIsForThisReason()
        {
            Add(RunOn.Always, "a");
            teardown.Add(RunOn.Always, () =>
            {
                Add(RunOn.Ended, "skipped");
                Add(RunOn.Always, "b");
                ran += "c";
            });
            teardown.Run(TeardownReason.Migrating);
            Assert.AreEqual("bca", ran);

            Add(RunOn.Ended, "skipped");
            Add(RunOn.Always, "d");
            LogAssert.Expect(LogType.Exception, new Regex("late step failed"));
            teardown.Add(RunOn.Always, () => throw new InvalidOperationException("late step failed"));
            Assert.AreEqual("bcad", ran);
        }

        [Test]
        public void Add_RejectsNull() => Assert.Throws<ArgumentNullException>(() => teardown.Add(RunOn.Always, null));

        /// <summary>The smallest session that follows the rules in <see cref="Teardown"/>'s docs.</summary>
        private sealed class Session
        {
            private readonly SafeEvent stopped = new SafeEvent();
            private int generation;

            public event Action Stopped { add => stopped.Add(value); remove => stopped.Remove(value); }
            public Teardown Teardown { get; private set; }

            public void Start() => Teardown = new Teardown(++generation);

            public void Stop(TeardownReason reason)
            {
                var ending = Teardown;
                Teardown = null;
                ending.Run(reason);
                stopped.Invoke();
            }
        }

        [Test]
        public void ANewSession_CanStartInsideStopped_AndTheOldCleanupLeavesItAlone()
        {
            var session = new Session();
            var log = new List<string>();
            void StartWithASystem()
            {
                session.Start();
                int generation = session.Teardown.Generation;
                log.Add($"set up {generation}");
                session.Teardown.Add(RunOn.Always, () => log.Add($"clean up {generation}"));
            }

            bool restart = true;
            session.Stopped += () =>
            {
                log.Add("stopped");
                if (!restart) return;
                restart = false;
                StartWithASystem();
            };
            session.Stopped += () => log.Add("stopped, second handler");

            StartWithASystem();
            var old = session.Teardown;
            session.Stop(TeardownReason.Ended);
            CollectionAssert.AreEqual(new[] { "set up 1", "clean up 1", "stopped", "set up 2", "stopped, second handler" }, log);

            // Something from the old session finishes late. It is cleaned up without touching the new one.
            log.Clear();
            Assert.AreNotEqual(old.Generation, session.Teardown.Generation);
            old.Add(RunOn.Always, () => log.Add("late clean up 1"));
            old.Run(TeardownReason.Ended);
            Assert.IsFalse(session.Teardown.HasStarted);
            CollectionAssert.AreEqual(new[] { "late clean up 1" }, log);

            log.Clear();
            session.Stop(TeardownReason.Ended);
            CollectionAssert.AreEqual(new[] { "clean up 2", "stopped", "stopped, second handler" }, log);
        }
    }
}
