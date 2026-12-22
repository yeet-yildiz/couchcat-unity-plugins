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
        public void AStepForEnded_AddedTooLate_RunsAtOnce_AfterEnded()
        {
            teardown.Run(TeardownReason.Ended);
            Add(RunOn.Ended, "a");
            Assert.AreEqual("a", ran);
        }

        [Test]
        public void Add_RejectsNull_AlsoWhenItIsTooLate()
        {
            Assert.Throws<ArgumentNullException>(() => teardown.Add(RunOn.Always, null));
            teardown.Run(TeardownReason.Ended);
            Assert.Throws<ArgumentNullException>(() => teardown.Add(RunOn.Always, null));
        }

        /// <summary>The session from the README.</summary>
        private sealed class Session
        {
            private readonly SafeEvent stopped = new SafeEvent();
            private int generation;
            private bool active;

            public event Action Stopped { add => stopped.Add(value); remove => stopped.Remove(value); }
            public Teardown Teardown { get; private set; }

            public void Start()
            {
                if (active) return;
                active = true;
                Teardown = new Teardown(++generation);
            }

            public void Stop(TeardownReason reason)
            {
                if (!active || Teardown.HasStarted) return;
                Teardown.Run(reason);
                active = false;
                stopped.Invoke();
            }
        }

        [Test]
        public void AStep_CanStopTheSessionAgain_AndAddALateStep()
        {
            var session = new Session();
            session.Stopped += () => ran += "stopped";
            session.Start();
            session.Teardown.Add(RunOn.Always, () => ran += "a,");
            session.Teardown.Add(RunOn.Always, () =>
            {
                session.Stop(TeardownReason.Ended);
                session.Teardown.Add(RunOn.Always, () => ran += "late,");
                ran += "b,";
            });
            session.Stop(TeardownReason.Ended);
            session.Stop(TeardownReason.Ended);
            Assert.AreEqual("late,b,a,stopped", ran);

            session.Teardown.Add(RunOn.Always, () => ran += ",later"); // no new session yet
            Assert.AreEqual("late,b,a,stopped,later", ran);
        }

        [Test]
        public void AStep_CannotStartANewSession()
        {
            var session = new Session();
            session.Start();
            var first = session.Teardown;
            first.Add(RunOn.Always, () =>
            {
                session.Start();
                session.Teardown.Add(RunOn.Always, () => ran += "late");
            });
            session.Stop(TeardownReason.Ended);
            Assert.AreSame(first, session.Teardown);
            Assert.AreEqual("late", ran);

            session.Start();
            Assert.AreEqual((2, false), (session.Teardown.Generation, session.Teardown.HasStarted));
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
