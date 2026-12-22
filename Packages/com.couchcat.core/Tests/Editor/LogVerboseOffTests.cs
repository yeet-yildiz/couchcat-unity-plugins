#undef COUCHCAT_VERBOSE // also when the project defines it
using NUnit.Framework;
using UnityEngine.TestTools;

namespace CouchCat.Core.Tests
{
    public class LogVerboseOffTests
    {
        [Test]
        public void WithoutTheSymbol_TheCallAndItsArgumentsAreGone()
        {
            int evaluated = 0;
            Log.Verbose("Net", $"tick {++evaluated}");
            Assert.AreEqual(0, evaluated);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
