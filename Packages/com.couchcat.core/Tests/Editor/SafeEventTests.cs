using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints; // AllocatingGCMemory() extension on Is.Not
using Is = UnityEngine.TestTools.Constraints.Is;

namespace CouchCat.Core.Tests
{
    public class SafeEventTests
    {
        private readonly List<string> calls = new List<string>();
        private SafeEvent changed;

        // What an owner exposes. Every test subscribes through it.
        private event Action Changed { add => changed.Add(value); remove => changed.Remove(value); }

        [SetUp]
        public void SetUp()
        {
            calls.Clear();
            changed = new SafeEvent();
        }

        private void A() => calls.Add("a");
        private void B() => calls.Add("b");
        private void C() => calls.Add("c");

        private static void Throw() => throw new InvalidOperationException("boom");
        private static void ExpectBoom() => LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: boom"));

        private string Raise()
        {
            calls.Clear();
            changed.Invoke();
            return string.Concat(calls);
        }

        [Test]
        public void Invoke_CallsSubscribersInOrder()
        {
            Assert.AreEqual("", Raise());
            Changed += B;
            Changed += A;
            Assert.AreEqual("ba", Raise());
        }

        [Test]
        public void AThrowingSubscriber_IsLogged_AndTheOthersStillRun()
        {
            Changed += A;
            Changed += Throw;
            Changed += B;
            ExpectBoom();
            Assert.AreEqual("ab", Raise());
        }

        [Test]
        public void ACombinedDelegate_IsStoredAsItsParts()
        {
            Action combined = A;
            combined += Throw;
            combined += B;
            Changed += combined;
            ExpectBoom();
            Assert.AreEqual("ab", Raise());

            Changed -= Throw;
            Assert.AreEqual("ab", Raise());
        }

        [Test]
        public void Remove_TakesAwayTheLastOne()
        {
            Changed += A;
            Changed += B;
            Changed += A;
            Changed -= A;
            Assert.AreEqual("ab", Raise());
            Changed -= A;
            Assert.AreEqual("b", Raise());
            Changed -= B;
            Assert.AreEqual("", Raise());
        }

        // The expected calls are what .NET's own events do. They are written out because combined
        // delegates in Unity's Mono throw IndexOutOfRangeException on this sequence.
        [Test]
        public void AddingAndRemoving_WorksLikeACSharpEvent()
        {
            Action ab = A;
            ab += B;
            Action ba = B;
            ba += A;
            var steps = new (bool add, Action handler, string calls)[]
            {
                (true, null, ""),
                (false, A, ""),
                (true, A, "a"),
                (true, ab, "aab"),
                (true, C, "aabc"),
                (true, ab, "aabcab"),
                (false, ba, "aabcab"),
                (false, null, "aabcab"),
                (false, ab, "aabc"),
                (true, B, "aabcb"),
                (false, C, "aabb"),
                (false, ab, "ab"),
                (false, ab, ""),
                (false, ab, ""),
                (true, ab, "ab"),
                (true, C, "abc"),
                (false, ab, "c"),
            };
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i].add) Changed += steps[i].handler;
                else Changed -= steps[i].handler;
                Assert.AreEqual(steps[i].calls, Raise(), $"after step {i}");
            }
        }

        [Test]
        public void Invoke_CallsTheSubscribersThereWereWhenItStarted()
        {
            Action addC = () => Changed += C;
            Action removeB = () => Changed -= B;
            Changed += addC;
            Changed += removeB;
            Changed += B;
            Assert.AreEqual("b", Raise(), "b is removed too late, c is added too late");
            Changed -= addC;
            Assert.AreEqual("c", Raise());
        }

        [Test]
        public void EveryArity_CallsTheSubscribersThereWereWhenItStarted()
        {
            string got = "";

            var one = new SafeEvent<int>();
            Action<int> oldOne = a => got += "old1;", newOne = a => got += "new1;";
            one.Add(a => { one.Remove(oldOne); one.Remove(newOne); one.Add(newOne); });
            one.Add(oldOne);
            one.Invoke(0);
            one.Invoke(0);

            var two = new SafeEvent<int, int>();
            Action<int, int> oldTwo = (a, b) => got += "old2;", newTwo = (a, b) => got += "new2;";
            two.Add((a, b) => { two.Remove(oldTwo); two.Remove(newTwo); two.Add(newTwo); });
            two.Add(oldTwo);
            two.Invoke(0, 0);
            two.Invoke(0, 0);

            var three = new SafeEvent<int, int, int>();
            Action<int, int, int> oldThree = (a, b, c) => got += "old3;", newThree = (a, b, c) => got += "new3;";
            three.Add((a, b, c) => { three.Remove(oldThree); three.Remove(newThree); three.Add(newThree); });
            three.Add(oldThree);
            three.Invoke(0, 0, 0);
            three.Invoke(0, 0, 0);

            Assert.AreEqual("old1;new1;old2;new2;old3;new3;", got);
        }

        [Test]
        public void AnInvokeInsideAnInvoke_RunsToTheEnd()
        {
            bool nested = false;
            Changed += A;
            Changed += () =>
            {
                if (nested) return;
                nested = true;
                Changed += C;
                changed.Invoke();
            };
            Changed += B;
            Assert.AreEqual("a" + "abc" + "b", Raise());
        }

        [Test]
        public void EveryArity_PassesItsArguments_AndSurvivesAThrow()
        {
            string got = "";
            var one = new SafeEvent<int>();
            Action<int> onOne = a => got += $"{a};";
            one.Add(a => Throw());
            one.Add(onOne);
            var two = new SafeEvent<int, string>();
            Action<int, string> onTwo = (a, b) => got += $"{a}{b};";
            two.Add((a, b) => Throw());
            two.Add(onTwo);
            var three = new SafeEvent<int, string, bool>();
            Action<int, string, bool> onThree = (a, b, c) => got += $"{a}{b}{c};";
            three.Add((a, b, c) => Throw());
            three.Add(onThree);

            for (int i = 0; i < 3; i++) ExpectBoom();
            one.Invoke(1);
            two.Invoke(2, "x");
            three.Invoke(3, "y", true);
            Assert.AreEqual("1;2x;3yTrue;", got);

            one.Remove(onOne);
            two.Remove(onTwo);
            three.Remove(onThree);
            for (int i = 0; i < 3; i++) ExpectBoom();
            one.Invoke(1);
            two.Invoke(2, "x");
            three.Invoke(3, "y", true);
            Assert.AreEqual("1;2x;3yTrue;", got);
        }

        [Test]
        public void AHandlerForABaseType_CanSubscribe()
        {
            object got = null;
            Action<object> onAny = value => got = value;
            var named = new SafeEvent<string>();
            named.Add(onAny);
            named.Invoke("x");
            Assert.AreEqual("x", got);
            named.Remove(onAny);
            named.Invoke("y");
            Assert.AreEqual("x", got);
        }

        [Test]
        public void Invoke_DoesNotAllocate()
        {
            int sum = 0;
            var one = new SafeEvent<int>();
            var two = new SafeEvent<int, int>();
            var three = new SafeEvent<int, int, int>();
            for (int i = 0; i < 3; i++)
            {
                Changed += () => sum++;
                one.Add(a => sum += a);
                two.Add((a, b) => sum += a + b);
                three.Add((a, b, c) => sum += a + b + c);
            }
            TestDelegate code = () =>
            {
                changed.Invoke();
                one.Invoke(1);
                two.Invoke(1, 2);
                three.Invoke(1, 2, 3);
            };
            code(); // warm up: first calls can JIT or initialise statics

            Assert.That(code, Is.Not.AllocatingGCMemory());
        }
    }
}
