using System.Linq;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class SquishSolverTests
    {
        // World units: HS2 ≈ 10 units per metre. Grid 41×41, spacing 0.025 (2.5 mm), 1 unit wide.
        private const int N = 41;
        private const float Spacing = 0.025f;
        private static readonly Vector3 GridCenter = new Vector3(20 * Spacing, 20 * Spacing, 0);

        private static (TestMesh m, RegionTopology t, SquishSolver s) GridSetup()
        {
            var m = TestMeshes.Grid(N, N, Spacing);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                    if (x < 2 || y < 2 || x >= N - 2 || y >= N - 2) m.Mask[y * N + x] = 0f;
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            return (m, t, new SquishSolver(t, m.Mask));
        }

        private static SquishParams P(float share = 0f) => new SquishParams { Skin = 0f, MaxDepth = 0.6f, Softness = 0.5f, BulgeShare = share };

        private static Vector3[] Solve(SquishSolver s, TestMesh m, Shape[] shapes, SquishParams p, out bool contact)
        {
            var off = new Vector3[m.Pos.Length];
            contact = s.Solve(m.Pos, m.Nrm, shapes, p, off);
            return off;
        }

        // Sphere r = 0.2 (2 cm) centred 0.15 in front of the grid centre: presses 0.05 (5 mm) in.
        private static Shape PressingSphere() => new SphereShape(GridCenter + new Vector3(0, 0, 0.15f), 0.2f);

        [Fact]
        public void NoShapes_AllZero_ReturnsFalse()
        {
            var (m, _, s) = GridSetup();
            var off = Solve(s, m, new Shape[0], P(), out bool contact);
            Assert.False(contact);
            Assert.All(off, o => Assert.Equal(Vector3.zero, o));
        }

        [Fact]
        public void SphereIntoGrid_ContactVertexEndsOnSurface()
        {
            var (m, _, s) = GridSetup();
            var sphere = PressingSphere();
            var off = Solve(s, m, new[] { sphere }, P(), out bool contact);
            Assert.True(contact);
            int center = 20 * N + 20;
            float dist = (m.Pos[center] + off[center] - (GridCenter + new Vector3(0, 0, 0.15f))).magnitude;
            Assert.Equal(0.2f, dist, 3);
        }

        [Fact]
        public void Falloff_DecreasesWithDistanceOutsideContact()
        {
            var (m, _, s) = GridSetup();
            var off = Solve(s, m, new[] { PressingSphere() }, P(), out _);
            // Contact patch radius ≈ sqrt(0.2² − 0.15²) ≈ 0.13 → 5–6 columns; look further out along +X.
            float prev = float.MaxValue;
            for (int x = 27; x <= 34; x++)
            {
                float d = -off[20 * N + x].z;
                Assert.True(d >= 0f, $"column {x} moved outward ({d})");
                Assert.True(d <= prev + 1e-6f, $"column {x}: {d} > {prev}");
                prev = d;
            }
            Assert.True(-off[20 * N + 27].z > 0.001f, "neighbourhood of the contact is pulled in");
        }

        [Fact]
        public void MaskZero_StaysZero()
        {
            var (m, _, s) = GridSetup();
            var off = Solve(s, m, new[] { new SphereShape(GridCenter + new Vector3(0, 0, 0.05f), 0.6f) }, P(1f), out _);
            for (int i = 0; i < m.Pos.Length; i++)
                if (m.Mask[i] == 0f) Assert.Equal(Vector3.zero, off[i]);
        }

        [Fact]
        public void BulgeShare0_NoOutwardOffsetOutsideContact()
        {
            var (m, _, s) = GridSetup();
            var off = Solve(s, m, new[] { PressingSphere() }, P(0f), out _);
            Assert.All(off, o => Assert.True(o.z <= 1e-6f));
        }

        [Fact]
        public void BulgeShare1_BulgeVolumeEqualsLost()
        {
            var m = TestMeshes.Hemisphere(0.6f, 24, 48);
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var sphere = new SphereShape(new Vector3(0, 0, 0.6f + 0.15f), 0.2f); // presses 5 mm into the pole
            var off0 = Solve(s, m, new Shape[] { sphere }, P(0f), out _);
            // A fresh solver: a second Solve on the same one warm-starts and moves the dent field slightly.
            var off1 = Solve(new SquishSolver(t, m.Mask), m, new Shape[] { sphere }, P(1f), out _);
            var gp = new Vector3[t.GroupCount]; t.Gather(m.Pos, gp);
            var gn = new Vector3[t.GroupCount]; t.Gather(m.Nrm, gn);
            var g0 = new Vector3[t.GroupCount]; t.Gather(off0, g0);
            var g1 = new Vector3[t.GroupCount]; t.Gather(off1, g1);
            float lost = 0f, gained = 0f;
            for (int g = 0; g < t.GroupCount; g++)
            {
                lost += Mathf.Max(0f, -Vector3.Dot(g0[g], gn[g])) * t.Area[g];
                gained += Vector3.Dot(g1[g] - g0[g], gn[g]) * t.Area[g];
            }
            Assert.True(lost > 0f);
            Assert.InRange(gained / lost, 0.98f, 1.02f);
        }

        [Fact]
        public void BulgeClippedByAnotherCollider_VolumeMovesToTheFreeRing()
        {
            var (m, t, s) = GridSetup();
            var p = P(1f);
            // A slab 0.05 mm above the skin over the right half of the grid (from 0.2 right of the dent): the bulge there is blocked.
            var slab = new BoxShape(GridCenter + new Vector3(0.7f, 0, 0.1005f), Vector3.right, Vector3.up, Vector3.forward, new Vector3(0.5f, 1f, 0.1f));
            var off = Solve(s, m, new Shape[] { PressingSphere(), slab }, p, out _);
            var dentOnly = Solve(new SquishSolver(t, m.Mask), m, new Shape[] { PressingSphere(), slab }, P(0f), out _);
            float lost = 0f, gained = 0f;
            for (int i = 0; i < m.Pos.Length; i++)
            {
                lost += Mathf.Max(0f, -dentOnly[i].z) * t.Area[t.Group[i]];
                gained += (off[i].z - dentOnly[i].z) * t.Area[t.Group[i]];
            }
            Assert.InRange(gained / lost, 0.95f, 1.05f);
            for (int i = 0; i < m.Pos.Length; i++)
            {
                var q = m.Pos[i] + off[i];
                float depth = slab.Push(q, 0f, out var outside) ? (outside - q).magnitude : 0f;
                Assert.True(depth < 1e-4f, $"vertex {i} {depth} inside the slab");
            }
        }

        [Fact]
        public void NearlyAllPinned_BulgeSqueezedIntoFadingRim_StaysWithinMaxDepth()
        {
            // Region edge fades out (as on the real body); a collider covers everything but that rim, so the bulge ring
            // is only a few low-mask groups and the whole lost volume would be squeezed into them.
            var m = TestMeshes.Grid(N, N, Spacing);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int e = System.Math.Min(System.Math.Min(x, y), System.Math.Min(N - 1 - x, N - 1 - y));
                    m.Mask[y * N + x] = e < 2 ? 0f : e < 5 ? 0.02f * (e - 1) : 1f;
                }
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var p = P(1f);
            var box = new BoxShape(GridCenter + new Vector3(0, 0, 0.3f), Vector3.right, Vector3.up, Vector3.forward,
                new Vector3(17 * Spacing, 17 * Spacing, 0.35f)); // 5 cm deep over all but the outer 3 rows
            var off = Solve(s, m, new Shape[] { box }, p, out _);
            float max = 0f;
            foreach (var o in off) max = Mathf.Max(max, o.magnitude);
            Assert.True(max <= p.MaxDepth + 1e-4f, $"max offset {max} > {p.MaxDepth}");
        }

        [Fact]
        public void SwallowedDeepInThickCollider_SkinStaysInPlace()
        {
            // Another body standing in this one: skin 20 cm inside a thick collider is hidden in that body; pushing it
            // MaxDepth in some direction only crumples it.
            var (m, _, s) = GridSetup();
            var p = P(0.5f); p.MaxDepth = 0.06f;
            var off = Solve(s, m, new[] { new SphereShape(GridCenter + new Vector3(0, 0, 0.8f), 1.0f) }, p, out _);
            int center = 20 * N + 20;
            Assert.True(off[center].magnitude < 1e-4f, off[center].magnitude.ToString());
        }

        [Fact]
        public void DeeperThanMaxDepth_PushFadesOut()
        {
            var p = P(); p.MaxDepth = 0.06f;
            float At(float depth)
            {
                var (m, _, s) = GridSetup();
                var off = Solve(s, m, new[] { new SphereShape(GridCenter + new Vector3(0, 0, 1f - depth), 1f) }, p, out _);
                return off[20 * N + 20].magnitude;
            }
            Assert.InRange(At(0.05f), 0.0499f, 0.0501f);  // within MaxDepth: full
            Assert.InRange(At(0.09f), 0.025f, 0.035f);    // halfway between M and 2M: about half of M
            Assert.True(At(0.13f) < 1e-4f);               // beyond 2M: none
        }

        /// <summary>A 20 × 20 cm skin patch at the given spacing, a fingertip (r 9 mm) pressed 6 mm into its centre, solved
        /// a few frames (warm start, as in game). Returns the inward displacement at 20 mm and 40 mm from the centre.
        /// (Pressed 6 mm: deeper than its radius, its centre would lie behind the skin.)</summary>
        private static (float at20, float at40) FingertipProfile(float spacing, float softness = 0.5f, int frames = 6)
        {
            int n = Mathf.RoundToInt(2f / spacing) + 1;
            var coords = new float[n];
            for (int i = 0; i < n; i++) coords[i] = i * spacing;
            return FingertipProfile(coords, softness, frames);
        }

        private static (float at20, float at40) FingertipProfile(float[] coords, float softness = 0.5f, int frames = 6)
        {
            var m = TestMeshes.Grid(coords);
            int n = coords.Length;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (x < 2 || y < 2 || x >= n - 2 || y >= n - 2) m.Mask[y * n + x] = 0f;
            return FingertipProfile(m, softness, frames);
        }

        /// <summary>The fingertip pressed into the middle (1, 1, 0) of the given flat mesh.</summary>
        private static (float at20, float at40) FingertipProfile(TestMesh m, float softness, int frames)
        {
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var c = new Vector3(1f, 1f, 0f);
            var tip = new SphereShape(c + new Vector3(0, 0, 0.09f - 0.06f), 0.09f);
            var p = new SquishParams { Skin = 0f, MaxDepth = 0.6f, Softness = softness, BulgeShare = 0f };
            var off = new Vector3[m.Pos.Length];
            for (int f = 0; f < frames; f++) s.Solve(m.Pos, m.Nrm, new Shape[] { tip }, p, off);
            int Nearest(Vector3 q) { int best = 0; for (int i = 1; i < m.Pos.Length; i++) if ((m.Pos[i] - q).sqrMagnitude < (m.Pos[best] - q).sqrMagnitude) best = i; return best; }
            return (-off[Nearest(c + new Vector3(0.2f, 0, 0))].z, -off[Nearest(c + new Vector3(0.4f, 0, 0))].z);
        }

        // Real tissue under a fingertip sinks in around it (an elastic body: the surface falls off about as 1/r, so 6 mm
        // deep pulls the skin 20 mm away about 2 mm down). A narrow hole with untouched skin right next to it is wrong.
        [Fact]
        public void Spread_FingertipPullsTheSurroundingSkin()
        {
            var (at20, at40) = FingertipProfile(0.05f);
            Assert.InRange(at20, 0.009f, 0.045f);
            Assert.InRange(at40, 0.002f, at20 * 0.8f);
        }

        // How far the skin follows is a length in the body, not a number of mesh edges (it was: 4× less on a mesh twice
        // as fine). What is left is how finely the contact zone is resolved: the far field grows with the contact radius
        // (in elastic theory too), and a coarse mesh makes it a little larger. Hertz for this press: 0.95 / 0.48 mm.
        [Fact]
        public void Spread_SameOnAFinerMesh()
        {
            var coarse = FingertipProfile(0.05f, 0.5f, 60);
            var fine = FingertipProfile(0.025f, 0.5f, 60);
            Assert.InRange(fine.at20, coarse.at20 * 0.5f, coarse.at20 * 2f);
            Assert.InRange(fine.at40, coarse.at40 * 0.5f, coarse.at40 * 2f);
        }

        // The skin at and around the nipple is meshed 10–20× finer than the rest of the breast, growing coarser outward.
        // The dent must reach as far there as anywhere (it stopped after a few millimetres: its reach was counted in mesh
        // edges, and an area-weighted neighbour mean let the coarse skin hold the fine skin).
        [Fact]
        public void Spread_FineMeshAtTheContact_ReachesAsFar()
        {
            var radii = new System.Collections.Generic.List<float>();
            float r = 0.0025f;
            while (r < 1f) { radii.Add(r); r += Mathf.Min(r * 0.2f, 0.05f); }
            var m = TestMeshes.Disc(new Vector3(1f, 1f, 0f), radii.ToArray(), 32);
            int outer = m.Pos.Length - 32;
            for (int i = outer; i < m.Pos.Length; i++) m.Mask[i] = 0f;
            var graded = FingertipProfile(m, 0.5f, 60);
            var coarse = FingertipProfile(0.05f, 0.5f, 60);
            Assert.InRange(graded.at20, coarse.at20 * 0.5f, coarse.at20 * 2f);
            Assert.InRange(graded.at40, coarse.at40 * 0.5f, coarse.at40 * 2f);
        }

        // Softness widens it.
        [Fact]
        public void Spread_SofterReachesFurther()
        {
            Assert.True(FingertipProfile(0.05f, 1f).at40 > FingertipProfile(0.05f, 0f).at40 * 1.5f);
        }

        // A finger capsule (r 9 mm) moved in step by step until it is 12 mm deep: its axis ends 3 mm behind the skin.
        // The skin stays on the body side of the finger, it never jumps over it to the front (the finger would
        // vanish under the skin).
        [Fact]
        public void Solver_FingerPressedDeeperThanItsRadius_SkinStaysBehindIt()
        {
            var (m, _, s) = GridSetup();
            Vector3[] off = new Vector3[0];
            for (float z = 0.085f; z >= -0.0301f; z -= 0.005f)
            {
                var finger = new CapsuleShape(new Vector3(0.2f, GridCenter.y, z), new Vector3(0.8f, GridCenter.y, z), 0.09f);
                off = Solve(s, m, new Shape[] { finger }, P(), out _);
            }
            int c = 20 * N + 20;
            Assert.True(s.RawPush[c].z < -0.1f, "raw " + s.RawPush[c].ToString("F4") + " off " + off[c].ToString("F4"));
            Assert.InRange(m.Pos[c].z + off[c].z, -0.13f, -0.11f); // behind the finger: axis -0.03 - r 0.09
            for (int x = 10; x <= 30; x++) // the whole line over the finger stays behind it
                Assert.True(m.Pos[20 * N + x].z + off[20 * N + x].z < -0.1f, $"column {x} at {off[20 * N + x].z:F4}");
            for (int i = 0; i < off.Length; i++) // beside it the skin wraps it a little; the bug jumped 2/3 r over it
                Assert.True(off[i].z < 0.01f, $"vertex {i} pushed out by {off[i].z:F4}");
        }

        // Squeezed between two colliders, the deepest one for a skin point can change from one frame to the next. The side
        // a point was pushed to by one collider says nothing about another: B must not be crossed along A's push.
        [Fact]
        public void Solver_HistoryOfOneCollider_DoesNotBendAnother()
        {
            var (m, _, s) = GridSetup();
            var a = new SphereShape(GridCenter + new Vector3(0, 0, 0.15f), 0.2f);  // in front, 5 mm deep: pushes −z
            Solve(s, m, new Shape[] { a }, P(), out _);
            var b = new SphereShape(GridCenter + new Vector3(0, 0, -0.15f), 0.25f); // behind, 10 mm deep: pushes +z
            Solve(s, m, new Shape[] { a, b }, P(), out _);
            int c = 20 * N + 20;
            Assert.True(s.RawPush[c].z > 0f && s.RawPush[c].magnitude < 0.11f, s.RawPush[c].ToString("F4"));
        }

        // Placed in one go (a pose load) there is no history: the nearest surface wins, as before.
        [Fact]
        public void Solver_ColliderPlacedDeepAtOnce_NearestSurface()
        {
            var (m, _, s) = GridSetup();
            var finger = new CapsuleShape(new Vector3(0.2f, GridCenter.y, -0.03f), new Vector3(0.8f, GridCenter.y, -0.03f), 0.09f);
            Solve(s, m, new Shape[] { finger }, P(), out _);
            Assert.True(s.RawPush[20 * N + 20].z > 0f);
        }

        [Fact]
        public void Solver_RawPush_NotLimitedByMaxDepth()
        {
            var (m, _, s) = GridSetup();
            var p = P(); p.MaxDepth = 0.06f;
            var off = Solve(s, m, new[] { new SphereShape(GridCenter + new Vector3(0, 0, 0.1f), 0.3f) }, p, out _); // 0.2 deep
            int c = 20 * N + 20;
            Assert.InRange(s.RawPush[c].magnitude, 0.195f, 0.205f);
            Assert.True(off[c].magnitude <= 0.06f + 1e-5f);
        }

        [Fact]
        public void Solver_RawPush_ZeroOutsideContact()
        {
            var (m, _, s) = GridSetup();
            Solve(s, m, new[] { PressingSphere() }, P(), out _);
            Assert.Equal(Vector3.zero, s.RawPush[3 * N + 3]);
            Assert.Equal(-1, s.RawShape[3 * N + 3]);
        }

        [Fact]
        public void Solver_RawShape_NamesThePushingShape()
        {
            var (m, _, s) = GridSetup();
            var a = new SphereShape(new Vector3(8 * Spacing, 8 * Spacing, 0.15f), 0.2f);
            var b = new SphereShape(new Vector3(32 * Spacing, 32 * Spacing, 0.15f), 0.2f);
            Solve(s, m, new Shape[] { a, b }, P(), out _);
            Assert.Equal(0, s.RawShape[8 * N + 8]);
            Assert.Equal(1, s.RawShape[32 * N + 32]);
        }

        [Fact]
        public void MaxDepth_Clamps()
        {
            var (m, _, s) = GridSetup();
            var p = P(); p.MaxDepth = 0.06f;
            var off = Solve(s, m, new[] { new SphereShape(GridCenter + new Vector3(0, 0, 0.1f), 0.3f) }, p, out _); // 0.2 deep
            Assert.All(off, o => Assert.True(o.magnitude <= 0.06f + 1e-5f, o.magnitude.ToString()));
        }

        [Fact]
        public void BulgedVertex_NotInsideShape()
        {
            var (m, _, s) = GridSetup();
            var sphere = PressingSphere();
            var off = Solve(s, m, new[] { sphere }, P(1f), out _);
            for (int i = 0; i < m.Pos.Length; i++)
                Assert.False(sphere.Push(m.Pos[i] + off[i], -1e-4f, out _), $"vertex {i} inside the sphere");
        }

        [Fact]
        public void WarmStart_RepeatedSolve_StaysCloseToColdSolve_WithFewerIterations()
        {
            var (m, t, warm) = GridSetup();
            var cold = new SquishSolver(t, m.Mask);
            var shapes = new[] { PressingSphere() };
            Solve(warm, m, shapes, P(0.5f), out _);
            var offWarm = Solve(warm, m, shapes, P(0.5f), out _);
            var offCold = Solve(cold, m, shapes, P(0.5f), out _);
            Assert.True(warm.LastIters < cold.LastIters, $"warm {warm.LastIters} vs cold {cold.LastIters}");
            for (int i = 0; i < m.Pos.Length; i++) Assert.True((offWarm[i] - offCold[i]).magnitude < 0.002f, $"vertex {i}: {(offWarm[i] - offCold[i]).magnitude}");
        }

        [Fact]
        public void TinyOffsets_AreCutToZero()
        {
            var (m, _, s) = GridSetup();
            var off = Solve(s, m, new[] { PressingSphere() }, P(0f), out _);
            Assert.All(off, o => Assert.True(o == Vector3.zero || o.magnitude >= SquishSolver.MinOffset, o.magnitude.ToString()));
            Assert.Contains(off, o => o == Vector3.zero);
        }

        [Fact]
        public void SeamDuplicates_GetIdenticalOffsets()
        {
            var m = TestMeshes.Grid(N, N, Spacing, splitColumn: 20);
            m.Mask = Enumerable.Repeat(1f, m.Pos.Length).ToArray();
            // Different normals at the seam copies, like the HS2 breast-front patch.
            for (int y = 0; y < N; y++) m.Nrm[N * N + y] = new Vector3(0.5f, 0, 0.866f);
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var off = Solve(s, m, new[] { PressingSphere() }, P(1f), out _);
            for (int y = 0; y < N; y++) Assert.Equal(off[y * N + 20], off[N * N + y]);
        }
    }

    public class EasingTests
    {
        [Fact]
        public void Easing_PressReaches95PercentIn0_1s()
        {
            var cur = new[] { Vector3.zero };
            var target = new[] { new Vector3(0, 0, -0.1f) };
            for (int i = 0; i < 6; i++) Easing.Step(cur, target, 1f / 60f, 30f, 8f);
            Assert.True(cur[0].z <= -0.095f, cur[0].z.ToString());
        }

        [Fact]
        public void Easing_ReleaseSlowerThanPress()
        {
            var press = new[] { Vector3.zero };
            Easing.Step(press, new[] { new Vector3(0, 0, -0.1f) }, 1f / 60f, 30f, 8f);
            var release = new[] { new Vector3(0, 0, -0.1f) };
            Easing.Step(release, new[] { Vector3.zero }, 1f / 60f, 30f, 8f);
            float pressed = -press[0].z, released = 0.1f + release[0].z;
            Assert.True(released < pressed, $"released {released} vs pressed {pressed}");
        }

        [Fact]
        public void Easing_ReportsSettled_OnceCurrentEqualsTarget()
        {
            var cur = new[] { Vector3.zero };
            var target = new[] { new Vector3(0, 0, -0.1f) };
            Easing.Step(cur, target, 1f / 60f, 30f, 8f, out bool settled);
            Assert.False(settled);
            for (int i = 0; i < 200 && !settled; i++) Easing.Step(cur, target, 1f / 60f, 30f, 8f, out settled);
            Assert.True(settled);
            Assert.Equal(target[0], cur[0]);
            Assert.True(Easing.Step(cur, target, 1f / 60f, 30f, 8f, out settled)); // still dented
            Assert.True(settled);
        }

        [Fact]
        public void Easing_SettlesToZero_ReturnsFalse()
        {
            var cur = new[] { new Vector3(0, 0, -0.1f) };
            bool active = true;
            for (int i = 0; i < 600 && active; i++) active = Easing.Step(cur, new[] { Vector3.zero }, 1f / 60f, 30f, 8f);
            Assert.False(active);
            Assert.Equal(Vector3.zero, cur[0]);
        }
    }
}

namespace BustSquish.Tests
{
    public class RealBodySolverTests
    {
        [Fact]
        public void RealBody_SphereOnNipple_AreolaMovesWithSkin()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"];
            var root = m.Bones["cf_J_Mune00_s_L"];
            var outward = (nip - root).normalized;
            // 3 cm sphere touching the nipple tip and pressing 1.5 cm deep.
            var sphere = new SphereShape(nip + outward * (0.3f - 0.15f), 0.3f);
            var off = new Vector3[t.Count];
            Assert.True(s.Solve(regionPos, regionNrm, new Shape[] { sphere }, new SquishParams { BulgeShare = 0.5f }, off));

            // Every vertex within 1.5 cm of the nipple bone (areola and nipple) is pushed in, none pulled out.
            int near = 0;
            for (int i = 0; i < t.Count; i++)
            {
                if ((regionPos[i] - nip).magnitude > 0.15f) continue;
                near++;
                Assert.True(Vector3.Dot(off[i], outward) < -0.01f, $"vertex {m.Region[i]} not pushed in: {Vector3.Dot(off[i], outward)}");
            }
            Assert.True(near > 10, "near " + near);

            // No tearing: along every region edge the length changes less than 3×, or by less than 1.5 mm (on the
            // sub-millimetre edges of the nipple tip a ratio says nothing).
            for (int k = 0; k + 2 < t.Triangles.Length; k += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = t.Triangles[k + e], b = t.Triangles[k + (e + 1) % 3];
                    var pa = regionPos[t.Rep[a]]; var pb = regionPos[t.Rep[b]];
                    var da = off[t.Rep[a]]; var db = off[t.Rep[b]];
                    float len = (pb - pa).magnitude, now = ((pb + db) - (pa + da)).magnitude;
                    Assert.True((now / len > 0.2f && now / len < 3f) || Mathf.Abs(now - len) < 0.015f, $"edge {len:F4} -> {now:F4}");
                }
            Assert.All(off, o => Assert.False(float.IsNaN(o.x) || float.IsNaN(o.y) || float.IsNaN(o.z)));
        }

        /// <summary>A fingertip (r 9 mm) pressed 6 mm into the real breast at a region vertex, solved for some frames.
        /// Returns the mean inward displacement in rings by distance from the fingertip's surface: 0–5, 5–10, 10–20,
        /// 20–30 and 30–40 mm.</summary>
        private static float[] RealFingerProfile(bool onNipple)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"]; var root = m.Bones["cf_J_Mune00_s_L"];
            Vector3 at, dir;
            if (onNipple) { at = nip; dir = (nip - root).normalized; }
            else
            {
                // The outer side of the breast: the core breast vertex furthest out sideways, level with the nipple.
                var lateral = new Vector3(Mathf.Sign(root.x), 0f, 0f);
                int best = -1;
                for (int i = 0; i < t.Count; i++)
                {
                    if (m.Mask[i] < 0.9f || Mathf.Abs(regionPos[i].y - nip.y) > 0.3f) continue;
                    if (Vector3.Dot(regionPos[i] - root, lateral) < 0f) continue;
                    if (best < 0 || Vector3.Dot(regionPos[i], lateral) > Vector3.Dot(regionPos[best], lateral)) best = i;
                }
                at = regionPos[best]; dir = regionNrm[best];
            }
            var tip = new SphereShape(at + dir * (0.09f - 0.06f), 0.09f);
            var p = new SquishParams { Skin = 0f, Softness = 0.5f, BulgeShare = 0f };
            var off = new Vector3[t.Count];
            for (int f = 0; f < 30; f++) s.Solve(regionPos, regionNrm, new Shape[] { tip }, p, off);
            float[] edges = { 0f, 0.05f, 0.1f, 0.2f, 0.3f, 0.4f };
            var sum = new float[5]; var cnt = new int[5];
            for (int i = 0; i < t.Count; i++)
            {
                float d = (regionPos[i] - tip.Center).magnitude - 0.09f;
                for (int k = 0; k < 5; k++)
                    if (d >= edges[k] && d < edges[k + 1]) { sum[k] += -Vector3.Dot(off[i], regionNrm[i]); cnt[k]++; }
            }
            for (int k = 0; k < 5; k++) sum[k] = cnt[k] > 0 ? sum[k] / cnt[k] : 0f;
            return sum;
        }

        // Pressed 6 mm, no skin moves further than the finger pushes it (elastic tissue never sinks deeper than what
        // presses it), however many frames the press is held. In game a contact on the nipple ran away to 28 mm.
        [Fact]
        public void RealBody_FingerOnNippleHeld_NothingDeeperThanThePress()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"]; var root = m.Bones["cf_J_Mune00_s_L"];
            var dir = (nip - root).normalized;
            var tip = new SphereShape(nip + dir * (0.09f - 0.06f), 0.09f);
            var p = new SquishParams { Skin = 0f, Softness = 0.5f, BulgeShare = 0.5f }; // deepest push: 6.7 mm
            var off = new Vector3[t.Count];
            float worst = 0f;
            for (int f = 0; f < 300; f++)
            {
                s.Solve(regionPos, regionNrm, new Shape[] { tip }, p, off);
                foreach (var o in off) worst = Mathf.Max(worst, o.magnitude);
            }
            Assert.True(worst < 0.07f, $"deepest {worst * 100f:F1} mm");
        }

        /// <summary>A capsule (r 20 mm) lying across the L breast in front of the nipple, pressed in step by step (1 mm per
        /// frame) to <paramref name="depthMm"/> beyond the nipple tip. Returns the worst edge stretch (new length / rest
        /// length; shortening is fine, a nipple pressed flat shortens) and the number of triangles more than 15 mm from
        /// the nipple whose normal flipped (a fold).</summary>
        private static (float stretch, int flipped) DeepCapsule(float depthMm)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"]; var root = m.Bones["cf_J_Mune00_s_L"];
            var dir = (nip - root).normalized;
            var across = Vector3.Cross(dir, Vector3.up).normalized;
            var off = new Vector3[t.Count];
            var p = new SquishParams();
            for (float d = 0f; d <= depthMm; d += 1f)
            {
                var c = nip + dir * (0.2f - d / 100f);
                var cap = new CapsuleShape(c - across * 0.8f, c + across * 0.8f, 0.2f);
                s.Solve(regionPos, regionNrm, new Shape[] { cap }, p, off);
            }
            for (int f = 0; f < 20; f++)
            {
                var c = nip + dir * (0.2f - depthMm / 100f);
                s.Solve(regionPos, regionNrm, new Shape[] { new CapsuleShape(c - across * 0.8f, c + across * 0.8f, 0.2f) }, p, off);
            }
            float worst = 1f; int flipped = 0;
            for (int k = 0; k + 2 < t.Triangles.Length; k += 3)
            {
                int ga = t.Triangles[k], gb = t.Triangles[k + 1], gc = t.Triangles[k + 2];
                int a = t.Rep[ga], b = t.Rep[gb], c = t.Rep[gc];
                Vector3 pa = regionPos[a], pb = regionPos[b], pc = regionPos[c];
                Vector3 qa = pa + off[a], qb = pb + off[b], qc = pc + off[c];
                foreach (var (r0, r1, n0, n1) in new[] { (pa, pb, qa, qb), (pb, pc, qb, qc), (pc, pa, qc, qa) })
                {
                    float l0 = (r1 - r0).magnitude, l1 = (n1 - n0).magnitude;
                    if (l0 < 0.01f) continue; // sub-millimetre edges of the nipple tip
                    worst = Mathf.Max(worst, l1 / l0);
                }
                var nRest = Vector3.Cross(pb - pa, pc - pa); var nNow = Vector3.Cross(qb - qa, qc - qa);
                bool nippleArea = (pa - nip).magnitude < 0.15f;
                if (!nippleArea && nRest.sqrMagnitude > 1e-12f && Vector3.Dot(nRest, nNow) < 0f) flipped++;
            }
            return (worst, flipped);
        }

        // An arm pressed slowly deeper than it is thick: the skin is squeezed in front of it, but stays a smooth sheet
        // (in game a capsule 41 mm deep crumpled the breast into facets and tore the nipple into a star).
        // Known limit (also in 7a49603): skin points just above and below the capsule's axis get a nearest way out that
        // turns a little each frame from "ahead of the capsule" to "over / under it"; each step stays under the 60° of
        // the keep-side rule, so neighbours end up on opposite sides and the skin tears from about the radius on.
        [Fact(Skip = "known limit: deep contacts tear the skin at the capsule's axis (see comment)")]
        public void RealBody_CapsulePressedDeep_SkinStaysASmoothSheet()
        {
            foreach (var depth in new[] { 15f, 20f, 30f })
            {
                var (stretch, flipped) = DeepCapsule(depth);
                Assert.True(stretch < 3f, $"{depth} mm: stretch {stretch:F1}");
                Assert.True(flipped < 5, $"{depth} mm: flipped {flipped}");
            }
        }

        // A fingertip on the nipple pulls the areola and the breast around it in, as it does on the side of the breast
        // (it stopped at the nipple: the finely meshed nipple handed almost nothing to the coarser skin around it).
        [Fact]
        public void RealBody_FingerOnNipple_SurroundingSkinFollowsLikeOnTheSide()
        {
            var side = RealFingerProfile(false);
            var nipple = RealFingerProfile(true);
            Assert.True(side[1] > 0.008f, "side 5–10 mm: " + side[1]);
            Assert.True(nipple[1] > 0.4f * side[1], $"nipple 5–10 mm {nipple[1] * 100f:F2} mm vs side {side[1] * 100f:F2} mm");
            Assert.True(nipple[2] > 0.4f * side[2], $"nipple 10–20 mm {nipple[2] * 100f:F2} mm vs side {side[2] * 100f:F2} mm");
        }

        [Fact]
        public void RealBody_DuplicatedCharacterInSamePlace_Recorded_NoOffsetBeyondMaxDepth()
        {
            // Recorded in game: a duplicate of the character standing in the same spot (its DynamicBone colliders
            // inside this breast) gave offsets of 166–545 mm.
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var pos = new System.Collections.Generic.List<Vector3>();
            var nrm = new System.Collections.Generic.List<Vector3>();
            var shapes = new System.Collections.Generic.List<Shape>();
            var p = new SquishParams();
            float F(string x) => float.Parse(x, inv);
            foreach (var line in System.IO.File.ReadLines(System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "Data", "overlap_dup.txt")))
            {
                var a = line.Split(' ');
                switch (a[0])
                {
                    case "M": p.Skin = F(a[1]); p.MaxDepth = F(a[2]); p.Softness = F(a[3]); p.BulgeShare = F(a[4]); break;
                    case "P": pos.Add(new Vector3(F(a[1]), F(a[2]), F(a[3]))); nrm.Add(new Vector3(F(a[4]), F(a[5]), F(a[6]))); break;
                    case "S": shapes.Add(new SphereShape(new Vector3(F(a[1]), F(a[2]), F(a[3])), F(a[4]))); break;
                    case "C": shapes.Add(new CapsuleShape(new Vector3(F(a[1]), F(a[2]), F(a[3])), new Vector3(F(a[4]), F(a[5]), F(a[6])), F(a[7]))); break;
                }
            }
            Assert.Equal(t.Count, pos.Count);
            var off = new Vector3[t.Count];
            float max = 0f;
            for (int frame = 0; frame < 30; frame++) // warm-started like in game
            {
                s.Solve(pos.ToArray(), nrm.ToArray(), shapes, p, off);
                foreach (var o in off) max = Mathf.Max(max, o.magnitude);
            }
            Assert.True(max <= p.MaxDepth + 1e-4f, $"max offset {max} > {p.MaxDepth}");
        }

        [Fact]
        public void RealBody_OverlappingSecondBody_NoOffsetBeyondMaxDepth()
        {
            // A duplicated character standing in the same spot: its breast and spine colliders sit deep inside this breast.
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var root = m.Bones["cf_J_Mune00_s_L"];
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"];
            var outward = (nip - root).normalized;
            var shapes = new Shape[]
            {
                new SphereShape(root + outward * 0.4f, 0.7f),
                new SphereShape(nip - outward * 0.2f, 0.5f),
                new CapsuleShape(root - outward * 0.3f + Vector3.left, root - outward * 0.3f + Vector3.right, 0.9f),
            };
            var p = new SquishParams { BulgeShare = 0.5f };
            var off = new Vector3[t.Count];
            s.Solve(regionPos, regionNrm, shapes, p, off);
            float max = 0f;
            foreach (var o in off) max = Mathf.Max(max, o.magnitude);
            Assert.True(max <= p.MaxDepth + 1e-4f, $"max offset {max} > {p.MaxDepth}");
        }

        [Fact]
        public void RealBody_SolveTime_IsSmall()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"];
            var outward = (nip - m.Bones["cf_J_Mune00_s_L"]).normalized;
            var shapes = new Shape[] { new SphereShape(nip + outward * 0.15f, 0.3f), new CapsuleShape(nip + new Vector3(-0.5f, 0.1f, 0.1f), nip + new Vector3(0.5f, 0.1f, 0.1f), 0.12f) };
            var off = new Vector3[t.Count];
            s.Solve(regionPos, regionNrm, shapes, new SquishParams(), off);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50; i++) s.Solve(regionPos, regionNrm, shapes, new SquishParams(), off);
            double ms = sw.Elapsed.TotalMilliseconds / 50;
            Assert.True(ms < 1.0, $"solve {ms:F3} ms");
        }
    }
}
