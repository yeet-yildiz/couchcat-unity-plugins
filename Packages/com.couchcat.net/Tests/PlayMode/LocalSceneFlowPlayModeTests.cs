using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    [PrebuildSetup(typeof(TestSceneInBuildSettings))]
    [PostBuildCleanup(typeof(TestSceneInBuildSettings))]
    public class LocalSceneFlowPlayModeTests
    {
        private const string Scene = TestSceneInBuildSettings.Name;

        private PlayModeWorld world;
        private LocalSceneFlow flow;
        private List<string> log;

        [SetUp]
        public void SetUp()
        {
            world = new PlayModeWorld();
            flow = new LocalSceneFlow(world.Session);
            log = new List<string>();
            flow.SceneLoadStarted += name => log.Add($"started {name}");
            flow.SceneLoaded += name => log.Add($"loaded {name}");
        }

        [TearDown]
        public void TearDown()
        {
            flow.Dispose();
            world.Dispose();
        }

        [UnityTest]
        public IEnumerator LoadScene_RaisesStartedThenLoaded_AndDespawnsWhatTheOldSceneHeld()
        {
            var door = world.Spawn();
            var despawned = new List<GameObject>();
            world.Spawner.Despawned += despawned.Add;

            flow.LoadScene(Scene);
            Assert.AreEqual(Scene, flow.CurrentScene);
            Assert.IsTrue(flow.IsLoading);
            CollectionAssert.AreEqual(new[] { $"started {Scene}" }, log);

            yield return new WaitUntil(() => !flow.IsLoading);

            CollectionAssert.AreEqual(new[] { $"started {Scene}", $"loaded {Scene}" }, log);
            CollectionAssert.AreEqual(new[] { door }, despawned);
            Assert.AreEqual(0, world.Objects.Objects.Count);
        }

        [UnityTest]
        public IEnumerator LoadScene_WhileLoading_IsRefused()
        {
            flow.LoadScene(Scene);

            LogAssert.Expect(LogType.Error, new Regex("is still loading"));
            flow.LoadScene(Scene);

            yield return new WaitUntil(() => !flow.IsLoading);
            Assert.AreEqual(1, log.FindAll(l => l.StartsWith("loaded")).Count);
        }

        [UnityTest]
        public IEnumerator LeavingWhileLoading_FinishesTheLoad_WithoutSceneLoaded()
        {
            flow.LoadScene(Scene);
            world.Session.Leave();
            world.Session.StartLocal(); // a new session doesn't revive the old load's event

            yield return new WaitUntil(() => !flow.IsLoading);

            CollectionAssert.AreEqual(new[] { $"started {Scene}" }, log);
            Assert.AreEqual(Scene, flow.CurrentScene);
        }

        [UnityTest]
        public IEnumerator ANewSession_StartedByAStoppedHandler_GetsSceneLoaded_WhoeverSubscribedFirst()
        {
            flow.Dispose();
            var session = world.Session;
            Action playAgain = null;
            playAgain = () =>
            {
                session.Stopped -= playAgain;
                session.StartLocal();
                flow.LoadScene(Scene);
            };
            session.Stopped += playAgain; // before the scene flow exists
            flow = new LocalSceneFlow(session);
            flow.SceneLoaded += name => log.Add($"loaded {name}");

            session.Leave();
            yield return new WaitUntil(() => !flow.IsLoading);

            CollectionAssert.AreEqual(new[] { $"loaded {Scene}" }, log);
        }

        [UnityTest]
        public IEnumerator DisposingWhileLoading_FinishesTheLoad_WithoutSceneLoaded()
        {
            flow.LoadScene(Scene);
            flow.Dispose();

            yield return new WaitUntil(() => !flow.IsLoading);

            CollectionAssert.AreEqual(new[] { $"started {Scene}" }, log);
        }

        [UnityTest]
        public IEnumerator AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            flow.SceneLoadStarted += _ => throw new InvalidOperationException("started failed");
            flow.SceneLoadStarted += _ => log.Add("started later");
            flow.SceneLoaded += _ => throw new InvalidOperationException("loaded failed");
            flow.SceneLoaded += _ => log.Add("loaded later");

            LogAssert.Expect(LogType.Exception, new Regex("started failed"));
            flow.LoadScene(Scene);
            LogAssert.Expect(LogType.Exception, new Regex("loaded failed"));
            yield return new WaitUntil(() => !flow.IsLoading);

            CollectionAssert.AreEqual(new[] { $"started {Scene}", "started later", $"loaded {Scene}", "loaded later" }, log);
        }
    }
}
