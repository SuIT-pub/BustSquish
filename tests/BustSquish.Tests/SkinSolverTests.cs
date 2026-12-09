using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class SkinSolverTests
    {
        // A thin finger (3 mm) pressed 25 mm into the skin within one frame, faster than the sub-steps can follow it
        // (each longer than the finger is thick): the skin stays under the finger, it does not slip out in front of it
        // and leave the finger inside the breast.
        [Fact]
        public void ThinFingerPressedFast_SkinStaysBehindIt()
        {
            var m = TestMeshes.Grid(21, 21, 0.1f); // 1 cm spacing, normals +z
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var solver = new SkinSolver(t, m.Mask);
            var p = new SquishParams { Skin = 0f, MaxDepth = 0.6f };
            var off = new Vector3[t.Count];
            var finger = new CapsuleShape(new Vector3(0.5f, 1f, 0.06f), new Vector3(1.5f, 1f, 0.06f), 0.03f);
            var shapes = new List<Shape> { finger };
            for (int i = 0; i < 5; i++) solver.Solve(m.Pos, m.Nrm, shapes, p, off);
            finger.Set(new Vector3(0.5f, 1f, -0.25f), new Vector3(1.5f, 1f, -0.25f), 0.03f);
            for (int i = 0; i < 5; i++) solver.Solve(m.Pos, m.Nrm, shapes, p, off);
            int under = 10 * 21 + 10; // (1, 1, 0): right under the finger's middle
            float z = m.Pos[under].z + off[under].z;
            Assert.True(z <= -0.25f - 0.03f + 0.005f, $"skin under the finger at z {z * 100f:F1} mm, finger axis at -25 mm");
        }

        // Pressed in slowly, it holds the skin all the way (the tissue around pulled the skin out over a thin finger).
        // Taken away, the skin comes back: a pressed point is held against the tissue only while something presses it.
        [Fact]
        public void ThinFingerPressedSlowly_HoldsThenReleases()
        {
            var m = TestMeshes.Grid(21, 21, 0.1f);
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var solver = new SkinSolver(t, m.Mask);
            var p = new SquishParams { Skin = 0f, MaxDepth = 0.6f };
            var off = new Vector3[t.Count];
            var finger = new CapsuleShape(new Vector3(0.5f, 1f, 0.06f), new Vector3(1.5f, 1f, 0.06f), 0.03f);
            var shapes = new List<Shape> { finger };
            const int under = 10 * 21 + 10;
            for (int k = 0; k <= 30; k++)
            {
                float zc = 0.06f - 0.31f * k / 30f;
                finger.Set(new Vector3(0.5f, 1f, zc), new Vector3(1.5f, 1f, zc), 0.03f);
                solver.Solve(m.Pos, m.Nrm, shapes, p, off);
                if (zc < -0.03f) Assert.True(off[under].z <= zc - 0.03f + 0.005f, $"frame {k}: skin {off[under].z * 100f:F1} mm, finger axis {zc * 100f:F1} mm");
            }
            finger.Set(new Vector3(0.5f, 1f, 0.5f), new Vector3(1.5f, 1f, 0.5f), 0.03f);
            for (int k = 0; k < 60; k++) solver.Solve(m.Pos, m.Nrm, shapes, p, off);
            Assert.True(off[under].z > -0.01f, $"skin still {off[under].z * 100f:F1} mm in after the finger left");
        }

        // Fabric over the skin: the skin keeps the garment's finger gap more from what presses it, so the hand rests on
        // the fabric (Plus clothing).
        [Fact]
        public void ExtraGap_KeepsSkinFartherFromCollider()
        {
            float Deepest(float gap)
            {
                var m = TestMeshes.Grid(21, 21, 0.1f);
                var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
                var solver = new SkinSolver(t, m.Mask);
                if (gap > 0f) { solver.ExtraGap = new float[t.GroupCount]; for (int g = 0; g < t.GroupCount; g++) solver.ExtraGap[g] = gap; }
                var p = new SquishParams { Skin = 0f, MaxDepth = 0.6f };
                var off = new Vector3[t.Count];
                var ball = new SphereShape(new Vector3(1f, 1f, 0.6f), 0.5f);
                var shapes = new List<Shape> { ball };
                for (int k = 0; k <= 20; k++) { ball.Set(new Vector3(1f, 1f, 0.6f - 0.2f * k / 20f), 0.5f); solver.Solve(m.Pos, m.Nrm, shapes, p, off); }
                const int under = 10 * 21 + 10;
                return ((m.Pos[under] + off[under]) - ball.Center).magnitude;
            }
            float without = Deepest(0f), with = Deepest(0.02f);
            Assert.True(with >= 0.5f + 0.02f - 0.002f, $"with gap: {with * 100f:F1} mm from the centre");
            Assert.True(with - without >= 0.015f, $"gap moved the skin only {(with - without) * 100f:F1} mm");
        }
    }
}
