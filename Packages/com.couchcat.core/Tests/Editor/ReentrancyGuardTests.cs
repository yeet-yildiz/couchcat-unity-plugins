using System;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints; // AllocatingGCMemory() extension on Is.Not
using Is = UnityEngine.TestTools.Constraints.Is;

namespace CouchCat.Core.Tests
{
    public class ReentrancyGuardTests
    {
        private ReentrancyGuard guard;
        private int runs;

        [SetUp]
        public void SetUp()
        {
            guard = new ReentrancyGuard();
            runs = 0;
        }

        private bool Run(Action inside = null)
        {
            if (!guard.TryEnter(out var scope)) return false;
            using (scope)
            {
                runs++;
                inside?.Invoke();
            }
            return true;
        }

        [Test]
        public void ACallFromInside_IsRefused_AndDoesNotLetGo()
        {
            Assert.IsTrue(Run(() =>
            {
                Assert.IsFalse(Run());
                Assert.IsFalse(Run(), "still refused");
                Assert.IsTrue(guard.IsEntered);
            }));
            Assert.AreEqual(1, runs);
            Assert.IsFalse(guard.IsEntered);
            Assert.IsTrue(Run());
        }

        [Test]
        public void AThrow_LetsGo()
        {
            Assert.Throws<InvalidOperationException>(() => Run(() => throw new InvalidOperationException()));
            Assert.IsFalse(guard.IsEntered);
            Assert.IsTrue(Run());
        }

        [Test]
        public void TheScopeOfARefusedEntry_DoesNothing()
        {
            Assert.IsTrue(guard.TryEnter(out var outer));
            Assert.IsFalse(guard.TryEnter(out var refused));
            refused.Dispose();
            Assert.IsTrue(guard.IsEntered);
            outer.Dispose();
            Assert.IsFalse(guard.IsEntered);
        }

        [Test]
        public void AnOldScope_CannotLetGoOfANewEntry()
        {
            guard.TryEnter(out var old);
            old.Dispose();
            guard.TryEnter(out var current);
            old.Dispose();
            Assert.IsTrue(guard.IsEntered);
            current.Dispose();
            Assert.IsFalse(guard.IsEntered);
        }

        [Test]
        public void Entering_DoesNotAllocate()
        {
            TestDelegate code = () => Run();
            code(); // warm up: first calls can JIT or initialise statics

            Assert.That(code, Is.Not.AllocatingGCMemory());
        }
    }
}
