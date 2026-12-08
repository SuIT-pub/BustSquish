using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class ChestLimitTests
    {
        private static readonly Vector3 Out = new Vector3(0, 0, 1); // skin normal

        [Fact]
        public void Limits_ChestSkinGetsTheMax_BreastTissueNone()
        {
            var lim = new float[3];
            ChestLimit.Limits(new[] { 0f, 0.2f, 0.5f }, 0.04f, lim);
            Assert.Equal(0.04f, lim[0], 5);
            Assert.True(lim[1] > 0.04f && !float.IsPositiveInfinity(lim[1]));
            Assert.True(float.IsPositiveInfinity(lim[2]));
        }

        [Fact]
        public void Limits_RiseWithBustWeight()
        {
            var w = new float[11];
            for (int i = 0; i <= 10; i++) w[i] = i * 0.035f;
            var lim = new float[11];
            ChestLimit.Limits(w, 0.04f, lim);
            for (int i = 1; i <= 10; i++) Assert.True(lim[i] >= lim[i - 1]);
        }

        [Fact]
        public void Apply_DeepChestDent_HeldUnderTheMax()
        {
            var off = new[] { -Out * 0.2f }; // 20 mm in
            ChestLimit.Apply(off, new[] { Out }, new[] { 0.04f });
            float d = -Vector3.Dot(off[0], Out);
            Assert.True(d > 0.03f && d <= 0.04f, $"depth {d}");
        }

        [Fact]
        public void Apply_ShallowDent_BarelyChanged()
        {
            var off = new[] { -Out * 0.005f }; // 0.5 mm in, max 4 mm
            ChestLimit.Apply(off, new[] { Out }, new[] { 0.04f });
            Assert.Equal(0.005f, -Vector3.Dot(off[0], Out), 3);
        }

        [Fact]
        public void Apply_KeepsBulgeAndSideways_AndBreastTissue()
        {
            var side = new Vector3(0.03f, 0, 0);
            var off = new[] { Out * 0.02f, side - Out * 0.2f, -Out * 0.2f };
            ChestLimit.Apply(off, new[] { Out, Out, Out }, new[] { 0.04f, 0.04f, float.PositiveInfinity });
            Assert.Equal(Out * 0.02f, off[0]);            // bulging out: not a dent
            Assert.Equal(0.03f, off[1].x, 5);              // sideways stretch kept
            Assert.Equal(-Out * 0.2f, off[2]);            // breast tissue: no limit
        }

        [Fact]
        public void Apply_ZeroMax_NoChestDent()
        {
            var off = new[] { -Out * 0.1f };
            ChestLimit.Apply(off, new[] { Out }, new[] { 0f });
            Assert.Equal(0f, Vector3.Dot(off[0], Out), 5);
        }
    }
}
