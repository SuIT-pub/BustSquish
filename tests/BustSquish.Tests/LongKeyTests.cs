using System.Collections.Generic;
using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class LongKeyTests
    {
        [Fact]
        public void EdgeKeysOfNearbyVertices_SpreadOverHashes()
        {
            // Edges of a mesh join nearby vertex numbers: long's own hash (high ^ low) puts them in a handful of buckets.
            var hashes = new HashSet<int>();
            int n = 0;
            for (int u = 0; u < 5000; u++)
                for (int d = 1; d <= 4; d++, n++)
                    hashes.Add(LongKey.Instance.GetHashCode(((long)u << 32) | (uint)(u + d)));
            Assert.True(hashes.Count > n * 0.99, $"{hashes.Count} distinct of {n}");
        }

        [Fact]
        public void EqualKeys_Equal()
        {
            Assert.True(LongKey.Instance.Equals(5L << 32 | 7, 5L << 32 | 7));
            Assert.False(LongKey.Instance.Equals(5L << 32 | 7, 7L << 32 | 5));
        }
    }
}
