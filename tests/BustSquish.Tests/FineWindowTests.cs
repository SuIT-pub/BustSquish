using System.Collections.Generic;
using System.Linq;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class FineWindowTests
    {
        private static (TestMesh m, RegionTopology t) Net()
        {
            var m = TestMeshes.Grid(21, 21, 0.1f); // 1 cm spacing, normals +z, 20 cm square
            return (m, RegionTopology.Build(m.Pos, m.Tris, m.Region));
        }

        private static CapsuleShape Finger(float z, bool fine) =>
            new CapsuleShape(new Vector3(0.8f, 1f, z), new Vector3(1.2f, 1f, z), 0.03f) { Fine = fine };

        private static Vector3[] GroupPos(TestMesh m, RegionTopology t) { var g = new Vector3[t.GroupCount]; t.Gather(m.Pos, g); return g; }

        [Fact]
        public void NoFineShape_SelectsNothing()
        {
            var (m, t) = Net();
            var active = new List<int>();
            int n = FineWindow.Select(t, GroupPos(m, t), new List<Shape> { Finger(0.02f, false) }, FineWindow.Radius, active);
            Assert.Equal(0, n);
            Assert.Empty(active);
        }

        [Fact]
        public void FineShape_SelectsOnlyNearGroups()
        {
            var (m, t) = Net();
            var gp = GroupPos(m, t);
            var finger = Finger(0.02f, true);
            var active = new List<int>();
            int n = FineWindow.Select(t, gp, new List<Shape> { finger }, FineWindow.Radius, active);
            Assert.True(n > 0);
            var b = finger.Bounds;
            foreach (int g in active)
            {
                var p = gp[g];
                var c = Vector3.Max(b.Min, Vector3.Min(b.Max, p));
                Assert.True((p - c).magnitude <= FineWindow.Radius + 0.1f * 1.5f + 1e-4f, $"group {g} at {p} is {(p - c).magnitude * 100f:F1} mm from the finger");
            }
            Assert.DoesNotContain(t.Group[0], active); // corner (0, 0)
        }

        private static Vector3[] PressIn(SkinSolver s, TestMesh m, RegionTopology t, List<int>? window, int frames)
        {
            var p = new SquishParams { Skin = 0f, MaxDepth = 0.6f };
            var off = new Vector3[t.Count];
            var finger = Finger(0.02f, true);
            var shapes = new List<Shape> { finger };
            for (int i = 0; i < frames; i++)
            {
                finger.Set(new Vector3(0.8f, 1f, 0.02f - 0.02f * i), new Vector3(1.2f, 1f, 0.02f - 0.02f * i), 0.03f);
                if (window != null) s.SetWindow(window);
                s.Solve(m.Pos, m.Nrm, shapes, p, off);
            }
            return off;
        }

        [Fact]
        public void WholeWindow_MatchesNoWindow()
        {
            var (m, t) = Net();
            var all = Enumerable.Range(0, t.GroupCount).ToList();
            var a = PressIn(new SkinSolver(t, m.Mask), m, t, null, 5);
            var b = PressIn(new SkinSolver(t, m.Mask), m, t, all, 5);
            for (int i = 0; i < a.Length; i++) Assert.True((a[i] - b[i]).magnitude < 1e-6f, $"vertex {i}: {a[i]} vs {b[i]}");
        }

        [Fact]
        public void HeldGroups_KeepTheirOffset()
        {
            var (m, t) = Net();
            var gp = GroupPos(m, t);
            var s = new SkinSolver(t, m.Mask);
            var finger = Finger(-0.05f, true);
            var shapes = new List<Shape> { finger };
            var active = new List<int>();
            FineWindow.Select(t, gp, shapes, FineWindow.Radius, active);
            var held = new Vector3[t.GroupCount];
            for (int g = 0; g < held.Length; g++) held[g] = new Vector3(0, 0, -0.01f);
            var off = new Vector3[t.Count];
            s.SetWindow(active);
            s.Hold(held);
            s.Solve(m.Pos, m.Nrm, shapes, new SquishParams { Skin = 0f, MaxDepth = 0.6f }, off);
            var isActive = new HashSet<int>(active);
            for (int v = 0; v < t.Count; v++)
            {
                if (isActive.Contains(t.Group[v])) continue;
                Assert.Equal(new Vector3(0, 0, -0.01f), off[v]);
            }
        }

        [Fact]
        public void GroupEnteringWindow_StartsFromHeldValue()
        {
            var (m, t) = Net();
            var s = new SkinSolver(t, m.Mask);
            var p = new SquishParams { Skin = 0f, MaxDepth = 0.6f };
            var held = new Vector3[t.GroupCount];
            for (int g = 0; g < held.Length; g++) held[g] = new Vector3(0, 0, -0.02f);
            var off = new Vector3[t.Count];
            var far = new List<Shape> { new CapsuleShape(new Vector3(5f, 5f, 5f), new Vector3(5.1f, 5f, 5f), 0.03f) };
            s.SetWindow(new List<int>());
            s.Hold(held);
            s.Solve(m.Pos, m.Nrm, far, p, off);
            // The whole net comes into the window: no held neighbour pulls it, only where it starts counts.
            var window = Enumerable.Range(0, t.GroupCount).ToList();
            // The held offsets change as the group comes in (the coarse net moved meanwhile): it starts from the new one.
            for (int g = 0; g < held.Length; g++) held[g] = new Vector3(0, 0, -0.05f);
            s.SetWindow(window);
            s.Hold(held);
            s.Solve(m.Pos, m.Nrm, far, p, off);
            float z = off[10 * 21 + 10].z;
            // The tissue fades an offset a little every solve; started from the old one it would end near -2 mm.
            Assert.True(z < -0.035f, $"newly active group at z {z * 100f:F2} mm, held at -5 mm now (-2 mm before)");
        }

        [Fact]
        public void WindowSolve_VisitsOnlyActive()
        {
            var (m, t) = Net();
            var gp = GroupPos(m, t);
            var s = new SkinSolver(t, m.Mask);
            var finger = Finger(-0.02f, true);
            var shapes = new List<Shape> { finger };
            var active = new List<int>();
            FineWindow.Select(t, gp, shapes, FineWindow.Radius, active);
            s.SetWindow(active);
            s.Hold(new Vector3[t.GroupCount]);
            SkinSolver.CandTotal = 0;
            s.Solve(m.Pos, m.Nrm, shapes, new SquishParams { Skin = 0f, MaxDepth = 0.6f }, new Vector3[t.Count]);
            Assert.Equal(active.Count, s.LastActive);
            Assert.True(SkinSolver.CandTotal <= (long)active.Count * shapes.Count * (s.MaxArriveSubsteps + 1), $"candidates {SkinSolver.CandTotal}");
            Assert.True(active.Count < t.GroupCount / 2, $"window {active.Count} of {t.GroupCount}");
        }
    }
}
