using System.Reflection;
using NUnit.Framework;

namespace CouchCat.SplitScreen.Tests
{
    public class SplitScreenAssemblyTests
    {
        [Test]
        public void RuntimeAssembly_Loads()
        {
            Assert.DoesNotThrow(() => Assembly.Load("CouchCat.SplitScreen"));
        }
    }
}
