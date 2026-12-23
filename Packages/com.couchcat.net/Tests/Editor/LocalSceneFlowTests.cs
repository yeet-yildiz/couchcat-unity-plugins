using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    /// <summary>The guards. Loading a scene needs play mode: see LocalSceneFlowPlayModeTests.</summary>
    public class LocalSceneFlowTests
    {
        private LocalSession session;
        private LocalSceneFlow flow;
        private int started;

        [SetUp]
        public void SetUp()
        {
            session = new LocalSession();
            session.StartLocal();
            flow = new LocalSceneFlow(session);
            flow.SceneLoadStarted += _ => started++;
            started = 0;
        }

        [TearDown]
        public void TearDown()
        {
            flow.Dispose();
            session.Leave(); // also resets Log.Side, which is static
        }

        [Test]
        public void LoadScene_IsAuthorityOnly()
        {
            session.Leave();
            var before = flow.CurrentScene;

            LogAssert.Expect(LogType.Error, new Regex("only the authority can change scenes"));
            flow.LoadScene("Anything");

            Assert.AreEqual(before, flow.CurrentScene);
            Assert.AreEqual(0, started);
        }

        [Test]
        public void LoadScene_WithoutAName_SaysSo()
        {
            LogAssert.Expect(LogType.Error, new Regex("no scene name was given"));
            flow.LoadScene(null);
            LogAssert.Expect(LogType.Error, new Regex("no scene name was given"));
            flow.LoadScene("");

            Assert.AreEqual(0, started);
            Assert.IsFalse(flow.IsLoading);
        }

        [Test]
        public void LoadScene_NotInTheBuildSettings_IsRefused()
        {
            LogAssert.Expect(LogType.Error, new Regex("NoSuchScene: it isn't in the build settings"));
            flow.LoadScene("NoSuchScene");

            Assert.AreEqual(0, started);
            Assert.IsFalse(flow.IsLoading);
        }
    }
}
