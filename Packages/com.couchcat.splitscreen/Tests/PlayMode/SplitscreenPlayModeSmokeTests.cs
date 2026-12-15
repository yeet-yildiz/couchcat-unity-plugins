using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace CouchCat.SplitScreen.Tests
{
    // Placeholder: replace with real PlayMode tests (AGENTS.md rule T1).
    public class SplitscreenPlayModeSmokeTests
    {
        [UnityTest]
        public IEnumerator RuntimeAssembly_LoadsInPlayMode()
        {
            yield return null;
            Assert.DoesNotThrow(() => Assembly.Load("CouchCat.SplitScreen"));
        }
    }
}
