using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class TwoLevelSkinTests
    {
        private static readonly SquishParams P = new SquishParams { Skin = 0f, MaxDepth = 0.6f };

        private static TwoLevelSkin Split(out TestMesh m, out int n, out int[] parents)
        {
            var (mesh, count, par, orig) = TestMeshes.SplitGrid(11, 11, 0.2f); // 2 cm coarse, 1 cm split, 20 cm square
            m = mesh; n = count; parents = par;
            return new TwoLevelSkin(m.Pos, m.Tris, orig, m.Region, m.Mask, m.Side, n, par);
        }

        // A thin finger along y = 11 cm: between two coarse rows (10 and 12 cm), right over a row of split vertices.
        private static CapsuleShape Finger(float z, bool fine) =>
            new CapsuleShape(new Vector3(0.6f, 1.1f, z), new Vector3(1.4f, 1.1f, z), 0.03f) { Fine = fine };

        private static Vector3 ParentMean(Vector3[] off, int[] parents, int n, int v) =>
            0.5f * (off[parents[2 * (v - n)]] + off[parents[2 * (v - n) + 1]]);

        private static Vector3[] Press(TwoLevelSkin s, TestMesh m, CapsuleShape finger, float to, int frames)
        {
            var off = new Vector3[m.Pos.Length];
            var shapes = new List<Shape> { finger };
            for (int i = 1; i <= frames; i++)
            {
                float z = 0.02f + (to - 0.02f) * i / frames;
                finger.Set(new Vector3(0.6f, 1.1f, z), new Vector3(1.4f, 1.1f, z), 0.03f);
                s.Solve(m.Pos, m.Nrm, shapes, P, off);
            }
            return off;
        }

        [Fact]
        public void CoarseOnlyWithoutSplit_MatchesSingleNet()
        {
            var m = TestMeshes.Grid(21, 21, 0.1f);
            var two = new TwoLevelSkin(m.Pos, m.Tris, m.Tris, m.Region, m.Mask, m.Side, int.MaxValue, new int[0]);
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var one = new SkinSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
            var a = new Vector3[m.Pos.Length]; var b = new Vector3[m.Pos.Length];
            var finger = new CapsuleShape(new Vector3(0.8f, 1f, 0.02f), new Vector3(1.2f, 1f, 0.02f), 0.03f);
            var shapes = new List<Shape> { finger };
            for (int i = 0; i < 5; i++)
            {
                float z = 0.02f - 0.02f * i;
                finger.Set(new Vector3(0.8f, 1f, z), new Vector3(1.2f, 1f, z), 0.03f);
                two.Solve(m.Pos, m.Nrm, shapes, P, a);
                one.Solve(m.Pos, m.Nrm, shapes, P, b);
            }
            for (int i = 0; i < a.Length; i++) Assert.True((a[i] - b[i]).magnitude < 1e-6f, $"vertex {i}: {a[i]} vs {b[i]}");
            Assert.Equal(0, two.LastWindow);
        }

        [Fact]
        public void NonFineShape_NoFineSolve_SplitVerticesFollowParents()
        {
            var s = Split(out var m, out int n, out var parents);
            var off = Press(s, m, Finger(0.02f, false), -0.08f, 6);
            Assert.Equal(0, s.LastWindow);
            for (int v = n; v < m.Pos.Length; v++)
                Assert.True((off[v] - ParentMean(off, parents, n, v)).magnitude < 1e-6f, $"split vertex {v}");
        }

        [Fact]
        public void FineShape_RunsWindow()
        {
            var s = Split(out var m, out _, out _);
            Press(s, m, Finger(0.02f, true), -0.05f, 6);
            Assert.True(s.LastWindow > 0, "no window");
            Assert.True(s.LastWindow < s.Full.GroupCount / 2, $"window {s.LastWindow} of {s.Full.GroupCount}");
        }

        [Fact]
        public void FineFinger_FormsBetweenCoarseVertices()
        {
            // The same press with a finger that is not marked fine: the coarse net alone (the finger slips between its
            // vertices; the split vertices only follow their parents).
            var coarse = Press(Split(out var m, out int n, out _), m, Finger(0.02f, false), -0.05f, 6);
            var fine = Press(Split(out _, out _, out _), m, Finger(0.02f, true), -0.05f, 6);
            // The split vertex at (1.0, 1.1): midpoint of (1.0, 1.0) and (1.0, 1.2), right under the finger's middle.
            int v = -1;
            for (int i = n; i < m.Pos.Length; i++) if ((m.Pos[i] - new Vector3(1.0f, 1.1f, 0f)).magnitude < 1e-4f) v = i;
            Assert.True(v >= 0, "no split vertex under the finger");
            float deeper = coarse[v].z - fine[v].z;
            Assert.True(deeper >= 0.03f, $"split vertex only {deeper * 100f:F1} mm deeper than with the coarse net alone");
        }

        // A hand dents, goes away for a while (no fine shape near: the fine net is skipped, the coarse one springs
        // back), then hovers over the same spot without touching: no ghost of the old dent.
        [Fact]
        public void HandComingBack_StartsFromCoarse_NoGhostDent()
        {
            var s = Split(out var m, out int n, out _);
            var finger = Finger(0.02f, true);
            var off = Press(s, m, finger, -0.08f, 6);
            int v = -1;
            for (int i = n; i < m.Pos.Length; i++) if ((m.Pos[i] - new Vector3(1.0f, 1.1f, 0f)).magnitude < 1e-4f) v = i;
            Assert.True(off[v].z < -0.03f, $"no dent to begin with ({off[v].z * 100f:F1} mm)");
            var away = new List<Shape> { new CapsuleShape(new Vector3(5f, 5f, 5f), new Vector3(5.1f, 5f, 5f), 0.03f) };
            for (int i = 0; i < 30; i++) s.Solve(m.Pos, m.Nrm, away, P, off);
            finger.Set(new Vector3(0.6f, 1.1f, 0.05f), new Vector3(1.4f, 1.1f, 0.05f), 0.03f); // 2 cm above the skin
            s.Solve(m.Pos, m.Nrm, new List<Shape> { finger }, P, off);
            Assert.True(s.LastWindow > 0, "no window");
            Assert.True(Mathf.Abs(off[v].z) < 0.002f, $"ghost dent {off[v].z * 100f:F1} mm under a finger that does not touch");
        }

        [Fact]
        public void OutsideWindow_SplitVerticesEqualParentMean()
        {
            var s = Split(out var m, out int n, out var parents);
            var finger = Finger(0.02f, true);
            var off = Press(s, m, finger, -0.05f, 6);
            var b = finger.Bounds;
            int checkedCount = 0;
            for (int v = n; v < m.Pos.Length; v++)
            {
                var p = m.Pos[v];
                var c = Vector3.Max(b.Min, Vector3.Min(b.Max, p));
                // Window: the radius plus one ring (up to 14 mm); a split vertex's parents lie up to 14 mm from it.
                if ((p - c).magnitude <= FineWindow.Radius + 0.3f) continue;
                checkedCount++;
                Assert.True((off[v] - ParentMean(off, parents, n, v)).magnitude < 1e-6f, $"split vertex {v} at {p}");
            }
            Assert.True(checkedCount > 0);
        }
    }
}
