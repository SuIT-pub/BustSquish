using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class FineLevelTests
    {
        [Fact]
        public void SplitVertex_IsMeanOfItsParents()
        {
            var (m, n, parents, _) = TestMeshes.SplitGrid(5, 5, 0.1f);
            var level = new FineLevel(m.Region, n, parents);
            var coarse = new Vector3[level.Coarse.Length];
            for (int k = 0; k < coarse.Length; k++) coarse[k] = new Vector3(k, 0, 0);
            var output = new Vector3[m.Region.Length];
            level.Interpolate(coarse, output);
            for (int k = 0; k < coarse.Length; k++) Assert.Equal(coarse[k], output[level.Coarse[k]]);
            for (int v = n; v < m.Pos.Length; v++)
            {
                var want = 0.5f * (output[parents[2 * (v - n)]] + output[parents[2 * (v - n) + 1]]);
                Assert.True((output[v] - want).magnitude < 1e-6f, $"vertex {v}: {output[v]} want {want}");
            }
        }

        [Fact]
        public void ChildOfSplitVertex_UsesInterpolatedParent()
        {
            // Vertices 0, 1 original; 2 = mid(0, 1); 3 = mid(0, 2).
            var level = new FineLevel(new[] { 0, 1, 2, 3 }, 2, new[] { 0, 1, 0, 2 });
            var output = new Vector3[4];
            level.Interpolate(new[] { new Vector3(4, 0, 0), new Vector3(0, 0, 0) }, output);
            Assert.Equal(new Vector3(2, 0, 0), output[2]);
            Assert.Equal(new Vector3(3, 0, 0), output[3]);
        }

        [Fact]
        public void ParentOutsideRegion_CountsAsZero()
        {
            // Region holds mesh vertices 0 and 2; vertex 2 = mid(0, 1), vertex 1 lies outside the region.
            var level = new FineLevel(new[] { 0, 2 }, 2, new[] { 0, 1 });
            Assert.Equal(new[] { 0 }, level.Coarse);
            var output = new Vector3[2];
            level.Interpolate(new[] { new Vector3(2, 0, 0) }, output);
            Assert.Equal(new Vector3(1, 0, 0), output[1]);
        }

        [Fact]
        public void NoSplit_HasSplitFalse_CoarseIsAll()
        {
            var level = new FineLevel(new[] { 0, 1, 2 }, int.MaxValue, new int[0]);
            Assert.False(level.HasSplit);
            Assert.Equal(new[] { 0, 1, 2 }, level.Coarse);
        }
    }
}
