using System;

namespace CouchCat.Beta
{
    public sealed class Beta
    {
        public event Action Changed;

        public void Raise()
        {
            Changed?.Invoke(); // unguarded: fixture
        }
    }
}
