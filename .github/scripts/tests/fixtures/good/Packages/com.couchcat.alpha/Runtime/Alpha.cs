using System;

namespace CouchCat.Alpha
{
    // Time.time and "?.Invoke(" in comments and strings must not be flagged.
    public static class Alpha
    {
        public static string Describe() => "x?.Invoke(y) and Time.time";
        /* Random.Range(0, 1) */
        public static int Twice(int value) => value * 2;
    }
}
