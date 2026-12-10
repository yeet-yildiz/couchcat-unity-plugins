using System.Reflection;
using NUnit.Framework;

namespace CouchCat.GamePlayer.Tests
{
    public class GamePlayerAssemblyTests
    {
        [Test]
        public void RuntimeAssembly_Loads()
        {
            Assert.DoesNotThrow(() => Assembly.Load("CouchCat.GamePlayer"));
        }
    }
}
