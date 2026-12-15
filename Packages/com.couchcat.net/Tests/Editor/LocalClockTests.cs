using CouchCat.Net.Local;
using NUnit.Framework;
using UnityEngine;

namespace CouchCat.Net.Tests
{
    public class LocalClockTests
    {
        [Test]
        public void Now_IsUnscaledTime_SoPausingDoesNotFreezeIt()
        {
            Assert.AreEqual(Time.unscaledTimeAsDouble, new LocalClock().Now);
        }
    }
}
