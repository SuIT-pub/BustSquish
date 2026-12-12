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


        [Fact]
        public void Breasts_CoreCount_IsBustAndBand_HaloAfter()
        {
            var r = Strip(1f, 0.2f, 0f, 0f, 0f);
            // Columns 0 and 1 are bust (weight >= 0.05), column 2 is the halo.
            Assert.Equal(4, r.CoreCount);
            Assert.Equal(6, r.Vertices.Length);
            for (int i = r.CoreCount; i < r.Vertices.Length; i++) Assert.Equal(0f, r.Mask[i]);
        }

        // Area strip: 8 columns × 2 rows (index = col * 2 + row), x = col. Bones: 0 seed L, 1 seed R, 2 other, 3 stop.
        private static readonly bool[] AreaSeed = { true, true, false, false };
        private static readonly bool[] AreaLeft = { true, false, false, false };
        private static readonly bool[] AreaStop = { false, false, false, true };

        private static RegionResult AreaStrip(float[] seed, float[] stop, bool[]? claimed = null, float band = 0f, float min = RegionSelect.MinBustWeight, float full = RegionSelect.FullBustWeight)
        {
            int cols = seed.Length, n = cols * 2;
            var idx = new int[n * 4]; var w = new float[n * 4]; var pos = new Vector3[n];
            for (int v = 0; v < n; v++)
            {
                int col = v / 2;
                pos[v] = new Vector3(col, v % 2, 0f);
                idx[v * 4] = 0; w[v * 4] = seed[col];
                idx[v * 4 + 1] = 3; w[v * 4 + 1] = stop[col];
                idx[v * 4 + 2] = 2; w[v * 4 + 2] = 1f - seed[col] - stop[col];
            }
            var tris = Enumerable.Range(0, cols - 1).SelectMany(c =>
            {
                int a = c * 2, b2 = c * 2 + 1, c2 = c * 2 + 2, d = c * 2 + 3;
                return new[] { a, b2, c2, b2, d, c2 };
            }).ToArray();
            return RegionSelect.SelectArea(n, idx, w, AreaSeed, AreaLeft, AreaStop, tris, pos, band, claimed ?? new bool[n], min, full);
        }

        [Fact]
        public void SelectArea_SeededAreCore_StopsAreNot()
        {
            var r = AreaStrip(new[] { 1f, 1f, 1f, 1f, 0.6f, 0f, 0f, 0f }, new[] { 0f, 0f, 0f, 0f, 0.4f, 1f, 1f, 1f });
            var core = r.Vertices.Take(r.CoreCount).ToArray();
            for (int v = 0; v < 8; v++) Assert.Contains(v, core);   // columns 0..3
            Assert.DoesNotContain(8, core); Assert.DoesNotContain(9, core); // column 4: stop weight 0.4
            Assert.Equal(r.Vertices.Length, r.Vertices.Distinct().Count());
        }

        [Fact]
        public void SelectArea_ClaimedNeverCore_MayBeHalo_MaskZeroBeside()
        {
            var claimed = new bool[16]; claimed[0] = claimed[1] = true; // column 0 belongs to an earlier area
            var r = AreaStrip(new[] { 1f, 1f, 1f, 1f, 1f, 0f, 0f, 0f }, new float[8], claimed);
            var core = r.Vertices.Take(r.CoreCount).ToList();
            Assert.DoesNotContain(0, core); Assert.DoesNotContain(1, core);
            Assert.Contains(0, r.Vertices.Skip(r.CoreCount));
            Assert.Equal(0f, r.Mask[core.IndexOf(2)]);   // column 1, next to the claimed column
            Assert.True(r.Mask[core.IndexOf(8)] > 0.99f); // column 4, far from it
        }

        [Fact]
        public void SelectArea_MaskZeroNextToStop()
        {
            var r = AreaStrip(new[] { 1f, 1f, 1f, 1f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f });
            var core = r.Vertices.Take(r.CoreCount).ToList();
            Assert.Equal(0f, r.Mask[core.IndexOf(8)]);   // column 4 touches the stop column 5
            Assert.True(r.Mask[core.IndexOf(0)] > 0.99f);
        }

        [Fact]
        public void SelectArea_SideFollowsSeedSide()
        {
            var r = AreaStrip(new[] { 1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f }, new float[8]);
            for (int i = 0; i < r.CoreCount; i++) Assert.Equal(0, r.Side[i]); // all seed weight is on the left bone
        }

        [Fact]
        public void SelectArea_WeakSeedWeights_FullAtLowerThreshold()
        {
            // A butt cheek: the seed bone carries little weight (0.15). With full weight 0.12 it moves freely.
            var r = AreaStrip(new[] { 0.15f, 0.15f, 0.15f, 0.15f, 0.15f, 0.15f, 0f, 0f }, new float[8], null, 0f, 0.03f, 0.12f);
            var core = r.Vertices.Take(r.CoreCount).ToList();
            Assert.True(r.Mask[core.IndexOf(4)] > 0.99f);
            var weak = AreaStrip(new[] { 0.15f, 0.15f, 0.15f, 0.15f, 0.15f, 0.15f, 0f, 0f }, new float[8]);
            Assert.True(weak.Mask[weak.Vertices.Take(weak.CoreCount).ToList().IndexOf(4)] < 0.5f);
        }
    }
}
