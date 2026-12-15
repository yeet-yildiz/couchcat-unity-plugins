using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;

namespace CouchCat.Net.Tests
{
    public class LocalMotionSyncTests
    {
        private GameObject go;

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        private static readonly Vector3 Target = new Vector3(1, 2, 3);
        private static readonly Quaternion Turned = Quaternion.Euler(0, 90, 0);

        [Test]
        public void Teleport_MovesAPlainTransform()
        {
            go = new GameObject("Plain", typeof(LocalMotionSync));

            go.GetComponent<LocalMotionSync>().Teleport(Target, Turned);

            Assert.AreEqual(Target, go.transform.position);
            Assert.That(Quaternion.Angle(Turned, go.transform.rotation), Is.LessThan(0.01f));
        }

        [Test]
        public void Teleport_MovesACharacterController_AndLeavesItEnabled()
        {
            go = new GameObject("Controller", typeof(CharacterController), typeof(LocalMotionSync));
            var controller = go.GetComponent<CharacterController>();

            go.GetComponent<LocalMotionSync>().Teleport(Target, Turned);

            Assert.AreEqual(Target, go.transform.position);
            Assert.IsTrue(controller.enabled);
        }

        [Test]
        public void Teleport_MovesARigidbody()
        {
            go = new GameObject("Body", typeof(Rigidbody), typeof(LocalMotionSync));
            var body = go.GetComponent<Rigidbody>();
            body.interpolation = RigidbodyInterpolation.Interpolate;

            go.GetComponent<LocalMotionSync>().Teleport(Target, Turned);

            Assert.AreEqual(Target, go.transform.position);
            Assert.AreEqual(Target, body.position);
        }
    }
}
