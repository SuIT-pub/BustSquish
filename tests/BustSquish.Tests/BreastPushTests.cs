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
        public void Depth_IndependentOfContactArea()
        {
            var one = new[] { new Vector3(0, 0.1f, 0), Vector3.zero };
            var two = new[] { new Vector3(0, 0.1f, 0), new Vector3(0, 0.1f, 0) };
            var area = new[] { 1f, 1f };
            BreastPush.Depth(one, area, new byte[2], null, out var a, out _);
            BreastPush.Depth(two, area, new byte[2], null, out var b, out _);
            Assert.Equal(0.1f, a.y, 5);
            Assert.Equal(0.1f, b.y, 5);
        }

        [Fact]
        public void Depth_DeepestContactDominates()
        {
            var push = new[] { new Vector3(0, 0.1f, 0), new Vector3(0, 0.01f, 0) };
            BreastPush.Depth(push, new[] { 1f, 1f }, new byte[2], null, out var l, out _);
            Assert.InRange(l.y, 0.09f, 0.093f); // (0.1² + 0.01²) / (0.1 + 0.01)
        }

        [Fact]
        public void Depth_SeparatesSides_AndIgnoresSkinThatDoesNotFollow()
        {
            var push = new[] { new Vector3(0.05f, 0, 0), new Vector3(0, 0.2f, 0), new Vector3(0, 0, 0.04f) };
            BreastPush.Depth(push, new[] { 1f, 1f, 1f }, new byte[] { 0, 0, 1 }, new[] { 1f, 0f, 1f }, out var l, out var r);
            Assert.True((new Vector3(0.05f, 0, 0) - l).magnitude < 1e-6f, l.ToString("F6"));
            Assert.True((new Vector3(0, 0, 0.04f) - r).magnitude < 1e-6f, r.ToString("F6"));
        }

        // An arm resting on the flank (skin that follows the breast a quarter) passes only a quarter of its push on: the
        // weighted mean alone would cancel the follow out and drive the breast as if the arm pressed the breast itself.
        [Fact]
        public void Depth_SkinThatFollowsLittle_PassesOnlyItsShare()
        {
            var push = new[] { new Vector3(0, 0, 0.06f), new Vector3(0, 0, 0.04f) };
            BreastPush.Depth(push, new[] { 1f, 1f }, new byte[] { 1, 1 }, new[] { 0.25f, 0.25f }, out _, out var r);
            Assert.InRange(r.z, 0.25f * 0.04f, 0.25f * 0.06f);
            Assert.True(r.x == 0f && r.y == 0f);
        }

        [Fact]
        public void NotIntoChest_DropsOnlyTheBackwardPart()
        {
            var fwd = new Vector3(0, 0, 1);
            Assert.Equal(new Vector3(0.3f, 0.2f, 0), BreastPush.NotIntoChest(new Vector3(0.3f, 0.2f, -0.5f), fwd));
            Assert.Equal(new Vector3(0.3f, 0.2f, 0.5f), BreastPush.NotIntoChest(new Vector3(0.3f, 0.2f, 0.5f), fwd));
        }

        [Fact]
        public void GiveWay_IsTheShareOfTheDepthTheBreastTakes()
        {
            // Breast spring k: force F moves it F / k. With target F = k · g/(1-g) · residual, the breast settles where
            // moved / (moved + residual) = g.
            float k = 0.05f, depth = 0.1f;
            foreach (float g in new[] { 0.25f, 0.5f, 0.8f })
            {
                float residual = depth, moved = 0f;
                for (int i = 0; i < 2000; i++)
                {
                    float f = BreastPush.TargetForce(residual, g, k);
                    moved += (f / k - moved) * 0.05f;
                    residual = depth - moved;
                }
                Assert.Equal(g, moved / depth, 2);
            }
            Assert.Equal(0f, BreastPush.TargetForce(0.1f, 0f, k));
            Assert.InRange(BreastPush.TargetForce(0.1f, 1f, k), 0f, 1f);
        }

        [Fact]
        public void LoopSpeed_KeepsTheLoopBandwidth()
        {
            Assert.Equal(3f, BreastPush.LoopSpeed(3f, 0.5f), 5); // G 1: the set speed
            foreach (float g in new[] { 0.1f, 0.5f, 0.8f, 0.9f, 0.95f, 1f })
            {
                float gain = Mathf.Clamp(g, 0f, BreastPush.MaxGiveWay) / (1f - Mathf.Clamp(g, 0f, BreastPush.MaxGiveWay));
                Assert.InRange(gain * BreastPush.LoopSpeed(3f, g), 0f, 6f + 1e-4f);
            }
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
