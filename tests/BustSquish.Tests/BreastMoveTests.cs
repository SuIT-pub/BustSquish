using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class BreastMoveTests
    {
        private static readonly Vector3 Wall = Vector3.forward;
        private static readonly Vector3 Pivot = Vector3.zero, Tip = new Vector3(0f, 0f, 1f);

        private static Vector3 Moves(Vector3 turn, Vector3 slide, Vector3 contact) => Vector3.Cross(turn, contact - Pivot) + slide;

        // An arm held 20 mm into the side of a breast: the breast gives way until Give way of the push is movement and
        // the rest dent (0.8: 16 mm moved, 4 mm dent).
        [Fact]
        public void SidePush_SettlesAtGiveWayShareMoved()
        {
            var m = new BreastMove();
            float depth = 0.2f, g = 0.8f;
            for (int f = 0; f < 600; f++)
            {
                float residual = Mathf.Max(depth - (-m.Moved(1).x), 0f); // the arm pushes the right breast towards -x
                BreastMove.Targets(Vector3.zero, new Vector3(-residual, 0f, 0f), Vector3.zero, Vector3.zero, Wall, Wall,
                    g, out var tL, out var tR);
                m.Ease(new[] { Vector3.zero, Vector3.zero }, new[] { tL, tR }, new[] { tL, tR }, 1f / 60f, BreastPush.LoopSpeed(3f, g), 6f);
            }
            Assert.Equal(-0.16f, m.Moved(1).x, 3);
            Assert.True(m.Settled);
        }

        [Fact]
        public void Targets_AtMostMaxShift()
        {
            BreastMove.Targets(Vector3.zero, new Vector3(0f, 2f, 0f), Vector3.zero, Vector3.zero, Wall, Wall,
                0.95f, out _, out var tR);
            Assert.Equal(BreastMove.MaxShift, tR.magnitude, 4);
        }

        // Pressed at the tip the breast turns about its root; the pressed point moves as far as asked.
        [Fact]
        public void Split_PressAtTheTip_Turns()
        {
            var u = new Vector3(0.1f, 0f, 0f);
            BreastMove.Split(u, Tip, Pivot, Tip, out var turn, out var slide);
            Assert.True(slide.magnitude < 1e-4f, slide.ToString("F4"));
            Assert.True((Moves(turn, slide, Tip) - u).magnitude < 1e-4f);
        }

        // Pressed at the base it mostly slides (RotateAtBase turns), the pressed point still moving as far as asked.
        [Fact]
        public void Split_PressAtTheBase_MostlySlides()
        {
            var contact = new Vector3(0.3f, 0f, 0f); var u = new Vector3(0f, 0.1f, 0f);
            BreastMove.Split(u, contact, Pivot, Tip, out var turn, out var slide);
            Assert.Equal((1f - BreastMove.RotateAtBase) * 0.1f, slide.y, 4);
            Assert.True((Moves(turn, slide, contact) - u).magnitude < 1e-4f);
        }

        // A push along the breast's axis (towards the root) cannot turn it: it slides.
        [Fact]
        public void Split_PushAlongTheAxis_Slides()
        {
            var u = new Vector3(0f, 0f, -0.1f);
            BreastMove.Split(u, Tip, Pivot, Tip, out var turn, out var slide);
            Assert.True(turn.magnitude < 1e-5f);
            Assert.Equal(u, slide);
        }

        // At most MaxTurn; the rest slides, the pressed point still moving as far as asked.
        [Fact]
        public void Split_AtMostMaxTurn()
        {
            var contact = new Vector3(0f, 0f, 0.1f); var u = new Vector3(0.2f, 0f, 0f);
            BreastMove.Split(u, contact, Pivot, Tip, out var turn, out var slide);
            Assert.Equal(BreastMove.MaxTurn, turn.magnitude, 4);
            Assert.True((Moves(turn, slide, contact) - u).magnitude < 1e-4f);
        }

        /// <summary>Two breasts as patches facing each other across x: left tissue in the plane x = 0 (and a column further
        /// out), right tissue at x = gap (and further out), 5 × 5 points 0.1 apart in y and z.</summary>
        private static (Vector3[] pos, byte[] side, float[] follow, Vector3[] nrm) Facing(float gap, float rightDy = 0f, bool facing = true, Vector3? normalL = null)
        {
            var pos = new System.Collections.Generic.List<Vector3>(); var side = new System.Collections.Generic.List<byte>();
            for (int s = 0; s < 2; s++)
                for (int layer = 0; layer < 5; layer++)
                    for (int y = 0; y < 5; y++)
                        for (int z = 0; z < 5; z++)
                        {
                            float x = s == 0 ? -layer * 0.1f : gap + layer * 0.1f;
                            pos.Add(new Vector3(x, y * 0.1f + (s == 1 ? rightDy : 0f), z * 0.1f)); side.Add((byte)s);
                        }
            var follow = new float[pos.Count];
            var nrm = new Vector3[pos.Count];
            for (int i = 0; i < follow.Length; i++) { follow[i] = 1f; nrm[i] = !facing ? Vector3.forward : normalL is Vector3 n ? (side[i] == 0 ? n : new Vector3(-n.x, n.y, n.z)) : side[i] == 0 ? Vector3.right : Vector3.left; }
            return (pos.ToArray(), side.ToArray(), follow, nrm);
        }

        // The right breast slid 15 mm towards the left one with 10 mm between them: they overlap by 5 mm.
        [Fact]
        public void MeetOverlap_SlidIntoTheOther_OverlapsByTheExcess()
        {
            var (pos, side, follow, nrm) = Facing(0.1f);
            float o = BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, new Vector3(-0.15f, 0f, 0f), Vector3.zero);
            Assert.Equal(0.05f, o, 4);
        }

        // Room left: no overlap, the other breast stays.
        [Fact]
        public void MeetOverlap_RoomLeft_None()
        {
            var (pos, side, follow, nrm) = Facing(0.1f);
            Assert.Equal(0f, BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, new Vector3(-0.08f, 0f, 0f), Vector3.zero), 5);
        }

        // Breasts that do not face each other (one far higher) pass beside each other.
        [Fact]
        public void MeetOverlap_NotFacing_None()
        {
            var (pos, side, follow, nrm) = Facing(0.1f, rightDy: 2f);
            Assert.Equal(0f, BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, new Vector3(-0.3f, 0f, 0f), Vector3.zero), 5);
        }

        // Turned, the inner side moves by its own lever, not as far as the tip: turning the right breast about a root
        // 1 behind its inner face (z = -1) by 0.1 rad about -y moves the inner face at z = 0..0.4 by 0.1..0.14 in -x.
        [Fact]
        public void MeetOverlap_Turned_ByEachPointsOwnWay()
        {
            var (pos, side, follow, nrm) = Facing(0.1f);
            float o = BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                new Vector3(0f, -0.1f, 0f), Vector3.zero, new Vector3(0.1f, 0f, -1f));
            Assert.Equal(0.04f, o, 3); // the face's front edge (z 0.4) comes 0.14, gap 0.1
        }

        // Touching already at rest (overlapping meshes): only coming closer counts.
        [Fact]
        public void MeetOverlap_TouchingAtRest_OnlyTheApproach()
        {
            var (pos, side, follow, nrm) = Facing(-0.02f);
            Assert.Equal(0f, BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, Vector3.zero, Vector3.zero), 5);
            Assert.Equal(0.03f, BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, new Vector3(-0.03f, 0f, 0f), Vector3.zero), 4);
        }

        // Skin facing forward, not towards the other breast (where both breasts' tissue meets on the breastbone), never
        // meets: the breasts touch where their surfaces face each other.
        [Fact]
        public void MeetOverlap_NotFacingEachOther_None()
        {
            var (pos, side, follow, nrm) = Facing(0f, facing: false);
            Assert.Equal(0f, BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, new Vector3(-0.05f, 0f, 0f), Vector3.zero), 5);
        }

        // The cleavage valley: skin on both sides turned a little towards the middle but facing forward, one surface
        // running from breast to breast, not two surfaces facing each other. It does not meet.
        [Fact]
        public void MeetOverlap_ValleyFacingForward_None()
        {
            var (pos, side, follow, nrm) = Facing(0.05f, normalL: new Vector3(0.35f, 0f, 0.94f));
            Assert.Equal(0f, BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, new Vector3(-0.15f, 0f, 0f), Vector3.zero), 5);
        }

        // Side walls of a deep cleavage, turned well towards each other: they meet.
        [Fact]
        public void MeetOverlap_WallsFacingEachOther_Meet()
        {
            var (pos, side, follow, nrm) = Facing(0.05f, normalL: new Vector3(0.8f, 0f, 0.6f));
            Assert.Equal(0.1f, BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                Vector3.zero, new Vector3(-0.15f, 0f, 0f), Vector3.zero), 4);
        }

        // Turned inward at the tip and pushed back there by the other breast: the turn goes back, the breast's outer side
        // stays (it is not slid out into whatever presses it from outside).
        [Fact]
        public void GiveBack_AtTheTip_TurnsBack()
        {
            Vector3 pivot = Vector3.zero, tip = new Vector3(0f, 0f, 1f), outer = new Vector3(-0.3f, 0f, 0.1f);
            var turn = new Vector3(0f, 0.2f, 0f); var slide = Vector3.zero; // tip 0.2 inward (+x)
            BreastMove.GiveBack(ref turn, ref slide, new Vector3(-0.2f, 0f, 0f), tip, pivot, tip);
            Assert.Equal(0f, (Vector3.Cross(turn, tip - pivot) + slide).x, 3);
            Assert.True((Vector3.Cross(turn, outer - pivot) + slide).x > -0.05f);
        }

        // Pushed back further than the turn allows: the rest slides, the point still goes back all the way.
        [Fact]
        public void GiveBack_PastMaxTurn_TheRestSlides()
        {
            Vector3 pivot = Vector3.zero, tip = new Vector3(0f, 0f, 1f);
            var turn = new Vector3(0f, -BreastMove.MaxTurn, 0f); var slide = Vector3.zero; // already turned outward fully
            BreastMove.GiveBack(ref turn, ref slide, new Vector3(-0.2f, 0f, 0f), tip, pivot, tip);
            Assert.True(turn.magnitude <= BreastMove.MaxTurn + 1e-5f);
            float before = Vector3.Cross(new Vector3(0f, -BreastMove.MaxTurn, 0f), tip).x;
            Assert.Equal(before - 0.2f, (Vector3.Cross(turn, tip - pivot) + slide).x, 3);
        }

        // Normals right at the edge of facing each other: the overlap fades in, it does not jump from frame to frame.
        [Fact]
        public void MeetOverlap_AtTheFacingEdge_Continuous()
        {
            float At(Vector3 n)
            {
                var (pos, side, follow, nrm) = Facing(0.05f, normalL: n.normalized);
                return BreastMove.MeetOverlap(pos, nrm, side, follow, Vector3.right, Vector3.zero, Vector3.zero, Vector3.zero,
                    Vector3.zero, new Vector3(-0.15f, 0f, 0f), Vector3.zero);
            }
            float a = At(new Vector3(0.7f, 0f, 0.714f)), b = At(new Vector3(0.714f, 0f, 0.7f));
            Assert.True(Mathf.Abs(a - b) < 0.02f, $"{a} vs {b}");
            Assert.True(a > 0.01f && b > 0.01f, $"{a} vs {b}");
        }

        // An arm across the breast from the front, a little slanted: it presses mostly into the chest and only a little
        // sideways. Pressed onto the chest, the breast is held there (friction), it does not slide out from under the arm.
        [Fact]
        public void Targets_PressedIntoTheChest_HeldByFriction()
        {
            BreastMove.Targets(new Vector3(-0.05f, 0f, -0.07f), Vector3.zero, Vector3.zero, Vector3.zero, Wall, Wall,
                0.8f, out var tL, out _);
            Assert.True(Mathf.Abs(tL.x) < 0.05f, $"slides {tL.x}");
        }

        // Mostly from the side with a little into the chest: still moves nearly as from the side alone.
        [Fact]
        public void Targets_PressedFromTheSide_StillMoves()
        {
            BreastMove.Targets(new Vector3(-0.1f, 0f, -0.02f), Vector3.zero, Vector3.zero, Vector3.zero, Wall, Wall,
                0.8f, out var tL, out _);
            Assert.True(tL.x < -0.3f, $"moves {tL.x}");
        }

        // The contact point jumps from frame to frame (fingers, palm): followed smoothly, so the share of turning does
        // not jitter with it.
        [Fact]
        public void FollowContact_JumpsAreSmoothed()
        {
            var c = BreastMove.FollowContact(Vector3.zero, new Vector3(1f, 0f, 0f), 1f / 15f);
            Assert.Equal(new Vector3(1f, 0f, 0f), c); // a fresh contact is taken as it is
            c = BreastMove.FollowContact(c, new Vector3(1.2f, 0f, 0f), 1f / 15f);
            Assert.InRange(c.x, 1.01f, 1.08f); // one frame of a jump moves it only a little
            for (int i = 0; i < 30; i++) c = BreastMove.FollowContact(c, new Vector3(1.2f, 0f, 0f), 1f / 15f);
            Assert.InRange(c.x, 1.19f, 1.2f); // two seconds later it is there
            Assert.Equal(c, BreastMove.FollowContact(c, Vector3.zero, 1f / 15f)); // a frame without contact keeps it
        }

        // A contact gone for a single frame (a lifted breast just touching the hand): the breast holds where it is, it
        // does not drop.
        [Fact]
        public void Ease_ContactGoneOneFrame_Holds()
        {
            var m = new BreastMove();
            var turn = new[] { new Vector3(0f, 0.1f, 0f), Vector3.zero };
            var none = new[] { Vector3.zero, Vector3.zero };
            for (int i = 0; i < 200; i++) m.Ease(turn, none, none, 1f / 15f, 1.2f, 8f);
            var before = m.Turn(0);
            m.Ease(none, none, none, 1f / 15f, 1.2f, 8f);
            Assert.Equal(before, m.Turn(0));
            Assert.False(m.Settled);
        }

        // Gone for good: after the hold it lets go at the release speed.
        [Fact]
        public void Ease_ContactGone_ReleasesAfterTheHold()
        {
            var m = new BreastMove();
            var turn = new[] { new Vector3(0f, 0.1f, 0f), Vector3.zero };
            var none = new[] { Vector3.zero, Vector3.zero };
            for (int i = 0; i < 200; i++) m.Ease(turn, none, none, 1f / 15f, 1.2f, 8f);
            for (int i = 0; i < 15; i++) m.Ease(none, none, none, 1f / 15f, 1.2f, 8f); // one second
            Assert.True(m.Turn(0).magnitude < 0.01f, $"{m.Turn(0).magnitude}");
        }
    }
}
