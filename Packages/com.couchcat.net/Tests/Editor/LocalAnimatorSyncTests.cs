using System.Text.RegularExpressions;
using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Net.Tests
{
    public class LocalAnimatorSyncTests
    {
        private GameObject go;

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        [Test]
        public void WithoutAnAnimator_TriggersLogAnErrorNamingTheObject()
        {
            go = new GameObject("NoAnimator", typeof(LocalAnimatorSync));
            var sync = go.GetComponent<LocalAnimatorSync>();

            LogAssert.Expect(LogType.Error, new Regex("SetTrigger on NoAnimator: there is no Animator"));
            sync.SetTrigger("Jump");
            LogAssert.Expect(LogType.Error, new Regex("ResetTrigger on NoAnimator: there is no Animator"));
            sync.ResetTrigger(1);
        }

        [Test]
        public void FindsTheAnimatorOnTheSameObject()
        {
            go = new GameObject("WithAnimator", typeof(Animator), typeof(LocalAnimatorSync));
            var sync = go.GetComponent<LocalAnimatorSync>();

            Assert.AreSame(go.GetComponent<Animator>(), sync.Animator);
            Assert.IsTrue(sync.HasAnimatorAuthority);
        }
    }
}
