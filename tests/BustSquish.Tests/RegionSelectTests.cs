using System.Linq;
using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class RegionSelectTests
    {
        // Bones: 0 = bust L, 1 = bust R, 2 = spine.
        private static readonly bool[] IsBust = { true, true, false };
        private static readonly bool[] IsLeft = { true, false, false };

        /// <summary>Strip of 4 quads: 5 columns × 2 rows, vertex index = col * 2 + row.
        /// Bust-L weight per column as given; the rest on the spine.</summary>
        private static RegionResult Strip(params float[] colWeight)
        {
            int n = 10;
            var idx = new int[n * 4];
            var w = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                float b = colWeight[v / 2];
                idx[v * 4] = 0; w[v * 4] = b;
                idx[v * 4 + 1] = 2; w[v * 4 + 1] = 1f - b;
            }
            var tris = Enumerable.Range(0, 4).SelectMany(c =>
            {
                int a = c * 2, b2 = c * 2 + 1, c2 = c * 2 + 2, d = c * 2 + 3;
                return new[] { a, b2, c2, b2, d, c2 };
            }).ToArray();
            return RegionSelect.Select(n, idx, w, IsBust, IsLeft, tris);
        }

        [Fact]
        public void BustWeight_IsTheRawWeightOnBustBones_HaloZero()
        {
            var r = Strip(1f, 0.2f, 0f, 0f, 0f);
            for (int i = 0; i < r.Vertices.Length; i++)
            {
                int col = r.Vertices[i] / 2;
                float expected = col == 0 ? 1f : col == 1 ? 0.2f : 0f;
                Assert.Equal(expected, r.BustWeight[i], 5);
            }
        }

        [Fact]
        public void VertexWithoutBustWeight_NotSelected_UnlessHalo()
        {
            var r = Strip(1f, 0.2f, 0f, 0f, 0f);
            Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, r.Vertices.OrderBy(i => i).ToArray());
            for (int i = 0; i < r.Vertices.Length; i++)
                if (r.Vertices[i] >= 4) Assert.Equal(0f, r.Mask[i]);
        }

        [Fact]
        public void Mask_IsSmoothstepOfBustWeight()
        {
            var r = Strip(0.35f, 0.2f, 0.05f, 0f, 0f);
            float MaskOf(int vertex) => r.Mask[System.Array.IndexOf(r.Vertices, vertex)];
            Assert.Equal(1f, MaskOf(0), 3);
            Assert.Equal(0.5f, MaskOf(2), 2);
            Assert.Equal(0f, MaskOf(4), 3);
        }

        [Fact]
        public void Side_FollowsLargerSideWeight()
        {
            var idx = new[] { 0, 1, 2, 0 };
            var w = new[] { 0.3f, 0.6f, 0.1f, 0f };
            var r = RegionSelect.Select(1, idx, w, IsBust, IsLeft, new int[0]);
            Assert.Single(r.Vertices);
            Assert.Equal((byte)1, r.Side[0]);
        }
    }
}
