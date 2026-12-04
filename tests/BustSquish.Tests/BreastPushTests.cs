using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class BreastPushTests
    {
        [Fact]
        public void Sum_SeparatesSides()
        {
            var push = new[] { new Vector3(0, 1, 0), new Vector3(0, 1, 0), new Vector3(1, 0, 0) };
            var area = new[] { 1f, 1f, 3f };
            var side = new byte[] { 0, 0, 1 };
            BreastPush.Sum(push, area, side, out var l, out var r);
            Assert.Equal(new Vector3(0, 2, 0), l);
            Assert.Equal(new Vector3(3, 0, 0), r);
        }

        [Fact]
        public void Sum_WeightsByHowMuchTheSkinFollowsTheBreast()
        {
            // Skin at the fold under the breast barely follows the breast bones: pressing there cannot move the breast.
            var push = new[] { new Vector3(0, 1, 0), new Vector3(0, 1, 0) };
            var area = new[] { 1f, 1f };
            var follow = new[] { 1f, 0.1f };
            BreastPush.Sum(push, area, new byte[2], follow, out var l, out _);
            Assert.Equal(1.1f, l.y, 5);
        }

        [Fact]
        public void Sum_NoContact_Zero()
        {
            BreastPush.Sum(new Vector3[4], new[] { 1f, 1f, 1f, 1f }, new byte[4], out var l, out var r);
            Assert.Equal(Vector3.zero, l);
            Assert.Equal(Vector3.zero, r);
        }

        [Fact]
        public void GroupSides_TakeTheRepresentativeVertexSide()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var gs = BreastPush.GroupSides(t, m.Side);
            Assert.Equal(t.GroupCount, gs.Length);
            for (int g = 0; g < t.GroupCount; g++) Assert.Equal(m.Side[t.Rep[g]], gs[g]);
        }
    }
}
