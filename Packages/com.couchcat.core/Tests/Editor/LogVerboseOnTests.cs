#define COUCHCAT_VERBOSE // must equal Log.VerboseSymbol
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CouchCat.Core.Tests
{
    public class LogVerboseOnTests
    {
        [Test]
        public void WithTheSymbol_ItLogs()
        {
            LogAssert.Expect(LogType.Log, $"[Net] {Log.Side} | tick 1");
            Log.Verbose("Net", "tick 1");
        }
    }
}
