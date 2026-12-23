using System.Collections.Generic;
using System.Text.RegularExpressions;
using CouchCat.Core;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    public class LocalSessionTests
    {
        private LocalSession session;
        private List<string> log;

        [SetUp]
        public void SetUp()
        {
            session = new LocalSession();
            log = new List<string>();
            session.Started += () => log.Add($"started active={session.IsActive}");
            session.Stopped += () => log.Add($"stopped active={session.IsActive}");
            session.Disconnected += reason => log.Add("disconnected");
        }

        [TearDown]
        public void TearDown() => session.Leave(); // also resets Log.Side, which is static

        [Test]
        public void BeforeStarting_NothingIsActive()
        {
            Assert.IsFalse(session.IsActive);
            Assert.IsFalse(session.IsAuthority);
            Assert.IsFalse(session.IsNetworked);
        }

        [Test]
        public void StartLocal_StartsAsAuthority_WithoutNetwork()
        {
            session.StartLocal();

            CollectionAssert.AreEqual(new[] { "started active=True" }, log);
            Assert.IsTrue(session.IsAuthority);
            Assert.IsFalse(session.IsNetworked);
        }

        [Test]
        public void Leave_RaisesOnlyStopped()
        {
            session.StartLocal();
            session.Leave();

            CollectionAssert.AreEqual(new[] { "started active=True", "stopped active=False" }, log);
            Assert.IsFalse(session.IsAuthority);
        }

        [Test]
        public void Leave_WithoutASession_DoesNothing()
        {
            session.Leave();
            CollectionAssert.IsEmpty(log);
        }

        [Test]
        public void HostAndJoin_FailWithDisconnectedThenStopped()
        {
            string reason = null;
            session.Disconnected += r => reason = r;

            session.Host();
            session.Join("127.0.0.1");

            CollectionAssert.AreEqual(new[] { "disconnected", "stopped active=False", "disconnected", "stopped active=False" }, log);
            Assert.AreEqual(LocalSession.NoNetworkReason, reason);
            Assert.IsFalse(session.IsActive);
        }

        [Test]
        public void Starting_WhileRunning_LogsAnErrorAndDoesNothing()
        {
            session.StartLocal();

            LogAssert.Expect(LogType.Error, new Regex("already running"));
            session.StartLocal();
            LogAssert.Expect(LogType.Error, new Regex("already running"));
            session.Host();
            LogAssert.Expect(LogType.Error, new Regex("already running"));
            session.Join("x");

            CollectionAssert.AreEqual(new[] { "started active=True" }, log);
        }

        [Test]
        public void AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            session.Started += () => throw new System.InvalidOperationException("started failed");
            session.Stopped += () => throw new System.InvalidOperationException("stopped failed");
            session.Started += () => log.Add("started later");
            session.Stopped += () => log.Add("stopped later");
            session.Disconnected += _ => throw new System.InvalidOperationException("disconnected failed");
            session.Disconnected += _ => log.Add("disconnected later");

            LogAssert.Expect(LogType.Exception, new Regex("started failed"));
            session.StartLocal();
            LogAssert.Expect(LogType.Exception, new Regex("stopped failed"));
            session.Leave();

            CollectionAssert.AreEqual(new[] { "started active=True", "started later", "stopped active=False", "stopped later" }, log);

            log.Clear();
            LogAssert.Expect(LogType.Exception, new Regex("disconnected failed"));
            LogAssert.Expect(LogType.Exception, new Regex("stopped failed"));
            session.Host();

            CollectionAssert.AreEqual(new[] { "disconnected", "disconnected later", "stopped active=False", "stopped later" }, log);
        }

        [Test]
        public void AStoppedHandler_CanStartANewSession()
        {
            System.Action playAgain = null;
            playAgain = () =>
            {
                session.Stopped -= playAgain;
                session.StartLocal();
            };
            session.Stopped += playAgain;
            session.StartLocal();

            session.Leave();

            Assert.IsTrue(session.IsActive);
        }

        [Test]
        public void LeavingFromAnEndingStep_DoesNothingMore()
        {
            int stopped = 0;
            session.Stopped += () => stopped++;
            session.Ending += () => session.Leave();
            session.StartLocal();

            session.Leave();

            Assert.AreEqual(1, stopped);
            Assert.IsFalse(session.IsActive);
        }

        [Test]
        public void Leave_RunsEndingThenEnded_WhileStillActive_WhoeverSubscribedFirst()
        {
            session.Ended += () => log.Add($"ended active={session.IsActive}");
            session.Ending += () => log.Add($"ending active={session.IsActive}");

            for (int i = 0; i < 2; i++) // each session has its own teardown
            {
                log.Clear();
                session.StartLocal();
                Assert.AreEqual(i + 1, session.Teardown.Generation);
                session.Leave();
                CollectionAssert.AreEqual(new[] { "started active=True", "ending active=True", "ended active=True", "stopped active=False" }, log);
            }
        }

        [Test]
        public void TheLogNamesThisMachinesSide_OnlyWhileASessionRuns()
        {
            string whenStarted = null, whenStopped = null;
            session.Started += () => whenStarted = Log.Side;
            session.Stopped += () => whenStopped = Log.Side;

            session.StartLocal();
            Assert.AreEqual("LOCAL", whenStarted);
            Assert.AreEqual("LOCAL", Log.Side);
            session.Leave();

            Assert.AreEqual("-", whenStopped);
        }

        [Test]
        public void Messages_CarryTheTagAndTheSide()
        {
            var netVar = new LocalNetVar<int>(session);
            LogAssert.Expect(LogType.Error, new Regex(@"^\[Net\] - \| LocalNetVar<Int32>\.Set: only the authority"));
            netVar.Set(1);

            session.StartLocal();
            LogAssert.Expect(LogType.Error, new Regex(@"^\[Net\] LOCAL \| LocalSession\.StartLocal: a session is already running"));
            session.StartLocal();
        }
    }
}
