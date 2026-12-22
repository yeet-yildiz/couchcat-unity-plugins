using System.Text;

namespace CouchCat.Core
{
    internal static class StrictUtf8
    {
        /// <summary>Throws on a lone surrogate and on invalid bytes, where the default encoding silently replaces them.</summary>
        public static readonly UTF8Encoding Encoding = new UTF8Encoding(false, true);
    }
}
