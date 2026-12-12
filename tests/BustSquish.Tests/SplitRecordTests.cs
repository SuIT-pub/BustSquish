using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class SplitRecordTests
    {
        private static readonly int[][] Before = { new[] { 0, 1, 2, 2, 1, 3 } };

        private static SplitRecord Split(out int[][] after, out int count)
        {
            var p = Subdivision.Plan(Before, 4, t => t == 0);
            after = p.Triangles;
            count = 4 + p.Midpoints.Count;
            return new SplitRecord(4, Before, count, after);
        }

        [Fact]
        public void RecognisesTheSplitMesh_AndACopyOfIt()
        {
            var r = Split(out var after, out int count);
            Assert.True(r.Matches(count, after));
            var copy = new[] { (int[])after[0].Clone() };
            Assert.True(r.Matches(count, copy));
        }

        [Fact]
        public void IgnoresTheUnsplitMesh()
        {
            var r = Split(out _, out _);
            Assert.False(r.Matches(4, Before));
        }

        [Fact]
        public void IgnoresAMeshWithOtherTriangles_SameCount()
        {
            var r = Split(out var after, out int count);
            var other = new[] { (int[])after[0].Clone() };
            int t = other[0][0]; other[0][0] = other[0][1]; other[0][1] = t;
            Assert.False(r.Matches(count, other));
        }

        [Fact]
        public void KeepsTheOriginalTriangles()
        {
            var r = Split(out _, out _);
            Assert.Equal(4, r.OriginalCount);
            Assert.Equal(Before[0], r.OriginalTriangles[0]);
        }
    }
}
