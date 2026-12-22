using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Core.Tests
{
    public class SafeEventPlayModeTests
    {
        private class Mover : MonoBehaviour
        {
            public void OnMoved(Vector3 position) => transform.position = position;
        }

        [UnityTest]
        public IEnumerator ADestroyedSubscriber_DoesNotStopTheOthers()
        {
            var moved = new SafeEvent<Vector3>();
            var forgotToUnsubscribe = new GameObject("destroyed").AddComponent<Mover>();
            var alive = new GameObject("alive").AddComponent<Mover>();
            try
            {
                moved.Add(forgotToUnsubscribe.OnMoved);
                moved.Add(alive.OnMoved);
                Object.Destroy(forgotToUnsubscribe.gameObject);
                yield return null;

                LogAssert.Expect(LogType.Exception, new Regex(nameof(MissingReferenceException)));
                moved.Invoke(Vector3.one);
                Assert.AreEqual(Vector3.one, alive.transform.position);
            }
            finally
            {
                Object.Destroy(alive.gameObject);
            }
        }
    }
}
