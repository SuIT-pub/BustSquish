using System.Collections.Generic;

namespace BustSquish.Core
{
    /// <summary>Hashing for long keys built from two or three small numbers (an edge's two vertex numbers, a grid cell).
    /// long's own hash is (high ^ low): for an edge of two nearby vertex numbers nearly every key collides (a 22k-triangle
    /// mesh took 400 ms to split). Mixed instead.</summary>
    public sealed class LongKey : IEqualityComparer<long>
    {
        public static readonly LongKey Instance = new LongKey();
        public bool Equals(long a, long b) => a == b;
        public int GetHashCode(long k)
        {
            ulong x = (ulong)k * 0x9E3779B97F4A7C15UL;
            return (int)(x ^ (x >> 32));
        }
    }
}
