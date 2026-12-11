using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class BreastPushTests
    {
        // A forearm deep in the lower half of a breast (posed without squish, arms crossed under the breasts): the skin
        // below its axis has its nearest way out downwards, but the breast gives way as a whole to the side most of it
        // lies on, up onto the arm. (Pushed by the nearest ways, the breast was pulled down and back into the chest.)
        [Fact]
        public void GiveWay_ArmDeepUnderTheBreast_LiftsIt()
        {
            var arm = new CapsuleShape(new Vector3(-1f, -0.3f, 0f), new Vector3(1f, -0.3f, 0f), 0.3f);
            var pos = new[] { new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0.2f, 0.3f), new Vector3(0f, -0.4f, 0.2f), new Vector3(0f, -0.5f, 0.1f) };
            var raw = new[] { Vector3.zero, Vector3.zero, new Vector3(0f, -0.15f, 0f), new Vector3(0f, -0.1f, 0f) };
            var shape = new[] { -1, -1, 0, 0 };
            var result = new Vector3[4];
            BreastPush.GiveWay(raw, shape, new Shape[] { arm }, pos, new[] { 1f, 1f, 1f, 1f }, new byte[4], result);
            Assert.Equal(Vector3.zero, result[0]);
            Assert.True(result[2].y > 0.1f && result[3].y > 0.05f, result[2].ToString("F3") + " " + result[3].ToString("F3"));
            Assert.Equal(raw[2].magnitude, result[2].magnitude, 4); // as deep as before, another way
        }

        // A touch (shallow against the collider's thickness) pushes the breast the way it presses the skin.
        [Fact]
        public void GiveWay_ShallowTouch_KeepsItsWay()
        {
            var hand = new CapsuleShape(new Vector3(-1f, -0.3f, 0f), new Vector3(1f, -0.3f, 0f), 0.3f);
            var pos = new[] { new Vector3(0f, 0.5f, 0f), new Vector3(0.5f, -0.1f, 0.4f) };
            var raw = new[] { Vector3.zero, new Vector3(0f, 0.01f, 0.003f) };
            var result = new Vector3[2];
            BreastPush.GiveWay(raw, new[] { -1, 0 }, new Shape[] { hand }, pos, new[] { 1f, 1f }, new byte[2], result);
            Assert.True(Vector3.Angle(raw[1], result[1]) < 5f, result[1].ToString("F4"));
        }

        // A hand pushing the right breast towards the left one, with no room between them: the right breast takes the
        // left one along, both move half the way (two equal springs pressed together).
        [Fact]
        public void BreastsMeet_OnePushedIntoTheOther_TakesItAlong()
        {
            var tL = Vector3.zero; var tR = new Vector3(-0.3f, 0.1f, 0f);
            BreastPush.BreastsMeet(ref tL, ref tR, Vector3.right, Vector3.left, 0f);
            Assert.Equal(-0.15f, tL.x, 5); // the left one moves away from the right, as far as the right one comes
            Assert.Equal(-0.15f, tR.x, 5);
            Assert.Equal(0.1f, tR.y, 5);    // the other ways stay
            Assert.Equal(0f, tL.y, 5);
        }

        // Pushed towards each other as hard, both stay where they meet.
        [Fact]
        public void BreastsMeet_BothPushedTogether_MeetInTheMiddle()
        {
            var tL = new Vector3(0.2f, 0f, 0f); var tR = new Vector3(-0.2f, 0f, 0f);
            BreastPush.BreastsMeet(ref tL, ref tR, Vector3.right, Vector3.left, 0.1f);
            Assert.Equal(0.05f, tL.x, 5);
            Assert.Equal(-0.05f, tR.x, 5);
        }

        // With room between them a breast moves in freely until it touches the other.
        [Fact]
        public void BreastsMeet_RoomLeft_NothingChanges()
        {
            var tL = Vector3.zero; var tR = new Vector3(-0.3f, 0f, 0.1f);
            BreastPush.BreastsMeet(ref tL, ref tR, Vector3.right, Vector3.left, 0.4f);
            Assert.Equal(Vector3.zero, tL);
            Assert.Equal(new Vector3(-0.3f, 0f, 0.1f), tR);
        }

        // Room between the breasts: the gap between the innermost breast tissue of each along the way across (skin that
        // barely follows the breast, the cleavage between them, does not count).
        [Fact]
        public void Room_GapBetweenTheInnermostBreastTissue()
        {
            var pos = new[] { new Vector3(-2f, 0f, 0f), new Vector3(-0.5f, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(0.6f, 0f, 0f), new Vector3(2f, 0f, 0f) };
            var side = new byte[] { 0, 0, 0, 1, 1 };
            var follow = new[] { 1f, 1f, 0.1f, 1f, 1f };
            Assert.Equal(1.1f, BreastPush.Room(pos, side, follow, Vector3.right, out int inL, out int inR), 5);
            Assert.Equal(1, inL); Assert.Equal(3, inR); // the innermost tissue of each
            pos[3] = new Vector3(-0.7f, 0f, 0f); // overlapping already: no room, not less
            Assert.Equal(0f, BreastPush.Room(pos, side, follow, Vector3.right), 5);
        }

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

        // The breast slides along the chest wall: it cannot go into it and its attachment holds it from coming off it.
        [Fact]
        public void AlongChestWall_KeepsTheSlideAndHoldsOffTheWall()
        {
            var n = new Vector3(0f, 0f, 1f);
            Assert.Equal(new Vector3(0.3f, 0.2f, 0f), BreastPush.AlongChestWall(new Vector3(0.3f, 0.2f, -0.5f), n, 0.3f));
            var off = BreastPush.AlongChestWall(new Vector3(0.3f, 0f, 0.5f), n, 0.3f);
            Assert.True((off - new Vector3(0.3f, 0f, 0.15f)).magnitude < 1e-6f, off.ToString("F4"));
        }

        // An arm behind the side of the left breast pushes it toward the middle and forward. On the chest wall (facing
        // forward and 19° outward) the breast goes mostly toward the middle.
        [Fact]
        public void AlongChestWall_ArmFromBehindTheSide_PushesTowardTheMiddle()
        {
            var wall = new Vector3(-0.33f, 0f, 0.94f).normalized; // left breast: outward is −x
            var push = new Vector3(0.059f, 0f, 0.048f);           // measured: toward the middle (+x) and forward
            var v = BreastPush.AlongChestWall(push, wall, 0.3f);
            Assert.True(v.x > 1.8f * v.z && v.x >= push.x, v.ToString("F4"));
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

        [RealDataFact]
        public void GroupSides_TakeTheRepresentativeVertexSide()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var gs = BreastPush.GroupSides(t, m.Side);
            Assert.Equal(t.GroupCount, gs.Length);
            for (int g = 0; g < t.GroupCount; g++) Assert.Equal(m.Side[t.Rep[g]], gs[g]);
        }

        // Where a breast is pressed: the mean of the pressed points, deep contacts counting most.
        [Fact]
        public void ContactPoint_DepthWeightedPerSide()
        {
            var push = new[] { new Vector3(0.3f, 0f, 0f), new Vector3(0.1f, 0f, 0f), Vector3.zero, new Vector3(0f, 0.2f, 0f) };
            var pos = new[] { new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(5f, 0f, 0f), new Vector3(0f, 2f, 0f) };
            BreastPush.ContactPoint(push, pos, new[] { 1f, 1f, 1f, 1f }, new byte[] { 0, 0, 0, 1 }, null, out var l, out var r);
            Assert.Equal(0.25f, l.x, 4);
            Assert.Equal(new Vector3(0f, 2f, 0f), r);
        }
    }
}
