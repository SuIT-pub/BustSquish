using System.Linq;
using BustSquish.Core;
using UnityEngine;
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

        /// <summary>Strip of <paramref name="cols"/> columns × 2 rows, 1 apart, vertex = col * 2 + row; bust-L weight 1 on
        /// the first <paramref name="bustCols"/> columns. With <paramref name="seamCol"/> ≥ 0 that column is split (its
        /// vertices duplicated for the quads right of it, as at a UV seam).</summary>
        private static RegionResult BandStrip(int cols, int bustCols, float band, int seamCol = -1)
        {
            var pos = new System.Collections.Generic.List<UnityEngine.Vector3>();
            for (int c = 0; c < cols; c++) for (int row = 0; row < 2; row++) pos.Add(new UnityEngine.Vector3(c, row, 0f));
            int dup = pos.Count;
            if (seamCol >= 0) { pos.Add(pos[seamCol * 2]); pos.Add(pos[seamCol * 2 + 1]); }
            int n = pos.Count;
            var idx = new int[n * 4]; var w = new float[n * 4];
            for (int v = 0; v < n; v++)
            {
                int col = (int)pos[v].x;
                float b = col < bustCols ? 1f : 0f;
                idx[v * 4] = 0; w[v * 4] = b; idx[v * 4 + 1] = 2; w[v * 4 + 1] = 1f - b;
            }
            var tris = new System.Collections.Generic.List<int>();
            for (int c = 0; c + 1 < cols; c++)
            {
                int a = c * 2, b2 = c * 2 + 1, c2 = c * 2 + 2, d = c * 2 + 3;
                if (c == seamCol) { a = dup; b2 = dup + 1; }
                tris.AddRange(new[] { a, b2, c2, b2, d, c2 });
            }
            return RegionSelect.Select(n, idx, w, IsBust, IsLeft, tris.ToArray(), pos.ToArray(), band);
        }

        // The region reaches past the breast across the skin around it (flank, rear base, under the breast): an arm
        // pressing there dents the skin instead of passing through where the breast's bone weights end. Fully free up
        // to a quarter of the band from the breast tissue, then fading out to 0 at the band.
        [Fact]
        public void Band_ReachesPastTheBreast_FadingWithDistance()
        {
            var r = BandStrip(12, 3, 4f); // breast columns 0..2; band 4 → columns 3..6 added, 7 the halo
            float MaskOf(int vertex) => r.Mask[System.Array.IndexOf(r.Vertices, vertex)];
            Assert.Equal(1f, MaskOf(2 * 2), 3);  // breast
            Assert.Equal(1f, MaskOf(3 * 2), 3);  // 1 away: within the first quarter
            Assert.Equal(1f - RegionSelect.SmoothStep(1f, 4f, 3f), MaskOf(5 * 2), 3); // 3 away
            Assert.Equal(0f, MaskOf(6 * 2), 3);  // at the band
            Assert.Contains(7 * 2, r.Vertices);   // halo
            Assert.DoesNotContain(8 * 2, r.Vertices);
            Assert.Equal(0f, r.BustWeight[System.Array.IndexOf(r.Vertices, 5 * 2)]); // follows the breast no more than before
            Assert.Equal((byte)0, r.Side[System.Array.IndexOf(r.Vertices, 5 * 2)]);   // the breast it borders
        }

        // A UV seam splits vertices; the distance runs on across it (same position, same skin).
        [Fact]
        public void Band_CrossesSeams()
        {
            var r = BandStrip(12, 3, 4f, seamCol: 4);
            Assert.Contains(5 * 2, r.Vertices);
            Assert.Contains(24, r.Vertices); // column 4's duplicate
            Assert.Equal(r.Mask[System.Array.IndexOf(r.Vertices, 4 * 2)], r.Mask[System.Array.IndexOf(r.Vertices, 24)], 4);
        }

    }
}
