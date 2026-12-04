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

            // No tearing: along every region edge the offsets differ by less than the edge itself.
            for (int k = 0; k + 2 < t.Triangles.Length; k += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = t.Triangles[k + e], b = t.Triangles[k + (e + 1) % 3];
                    var pa = regionPos[t.Rep[a]]; var pb = regionPos[t.Rep[b]];
                    var da = off[t.Rep[a]]; var db = off[t.Rep[b]];
                    float stretch = ((pb + db) - (pa + da)).magnitude / (pb - pa).magnitude;
                    Assert.InRange(stretch, 0.2f, 3f);
                }
            Assert.All(off, o => Assert.False(float.IsNaN(o.x) || float.IsNaN(o.y) || float.IsNaN(o.z)));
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
