using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class ChestLimitTests
    {
        private static readonly Vector3 Out = new Vector3(0, 0, 1); // skin normal

        [Fact]
        public void Limits_ChestSkinGetsTheMax_BreastItsThicknessMore()
        {
            var lim = new float[3];
            // Heights in front of the root plane; the chest wall at 0.55 (55 mm).
            ChestLimit.Limits(new[] { 0.3f, 0.55f, 1.15f }, new byte[3], 0.55f, 0.55f, 0.04f, lim);
            Assert.Equal(0.04f, lim[0], 5);
            Assert.Equal(0.04f, lim[1], 5);
            Assert.Equal(0.04f + 0.6f, lim[2], 4); // a breast 60 mm thick can be pressed flat, and the chest skin under it
        }

        [Fact]
        public void Limits_EachSideItsOwnWall()
        {
            var lim = new float[2];
            ChestLimit.Limits(new[] { 0.8f, 0.8f }, new byte[] { 0, 1 }, 0.5f, 0.7f, 0f, lim);
            Assert.Equal(0.3f, lim[0], 5);
            Assert.Equal(0.1f, lim[1], 5);
        }

        [Fact]
        public void Wall_HighestChestSkinNotTheBreast()
        {
            // Chest skin (bust weight < 0.05) from 0 to 0.6 on the left; the breast far in front must not count.
            int n = 101;
            var h = new float[n + 3]; var w = new float[n + 3]; var side = new byte[n + 3];
            for (int i = 0; i < n; i++) h[i] = 0.6f * i / (n - 1);
            for (int i = n; i < n + 3; i++) { h[i] = 1.2f; w[i] = 1f; }
            ChestLimit.Wall(h, w, side, out float left, out float right);
            Assert.Equal(0.54f, left, 2); // 90th percentile: a few far-forward points do not lift it
            Assert.True(float.IsNaN(right)); // no chest skin on the right
        }

        [Fact]
        public void Apply_SeamVerticesStayTogether()
        {
            // Two vertices at one position (a UV seam) with different normals: both move the same, the seam stays shut.
            var n1 = new Vector3(0, 0.3f, 1).normalized; var n2 = new Vector3(0, -0.3f, 1).normalized;
            var off = new[] { -Out * 0.2f, -Out * 0.2f };
            ChestLimit.Apply(off, new[] { n1, n2 }, new[] { 0.04f, 0.04f }, new[] { 0, 0 }, new[] { 0 });
            Assert.Equal(off[0], off[1]);
        }

        [Fact]
        public void Apply_DeepChestDent_HeldUnderTheMax()
        {
            var off = new[] { -Out * 0.2f }; // 20 mm in
            ChestLimit.Apply(off, new[] { Out }, new[] { 0.04f }, new[] { 0 }, new[] { 0 });
            float d = -Vector3.Dot(off[0], Out);
            Assert.True(d > 0.03f && d <= 0.04f, $"depth {d}");
        }

        [Fact]
        public void Apply_ShallowDent_BarelyChanged()
        {
            var off = new[] { -Out * 0.005f }; // 0.5 mm in, max 4 mm
            ChestLimit.Apply(off, new[] { Out }, new[] { 0.04f }, new[] { 0 }, new[] { 0 });
            Assert.Equal(0.005f, -Vector3.Dot(off[0], Out), 3);
        }

        [Fact]
        public void Apply_KeepsBulgeAndSideways_AndBreastTissue()
        {
            var side = new Vector3(0.03f, 0, 0);
            var off = new[] { Out * 0.02f, side - Out * 0.2f, -Out * 0.2f };
            ChestLimit.Apply(off, new[] { Out, Out, Out }, new[] { 0.04f, 0.04f, float.PositiveInfinity }, new[] { 0, 1, 2 }, new[] { 0, 1, 2 });
            Assert.Equal(Out * 0.02f, off[0]);            // bulging out: not a dent
            Assert.Equal(0.03f, off[1].x, 5);              // sideways stretch kept
            Assert.Equal(-Out * 0.2f, off[2]);            // breast tissue: no limit
        }

        [Fact]
        public void Apply_ZeroMax_NoChestDent()
        {
            var off = new[] { -Out * 0.1f };
            ChestLimit.Apply(off, new[] { Out }, new[] { 0f }, new[] { 0 }, new[] { 0 });
            Assert.Equal(0f, Vector3.Dot(off[0], Out), 5);
        }
    }
}
