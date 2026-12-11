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

        // The same finger, and then another collider comes into the gathered area ahead of it in the list (in game a
        // thigh collider as the pose settled): the skin it holds keeps to it (held by its index in the list, the skin
        // let go and jumped over the finger).
        [Fact]
        public void Solver_ShapeAddedAheadInTheList_HeldSkinStaysBehindFinger()
        {
            var (m, _, s) = GridSetup();
            Vector3[] off = new Vector3[0];
            CapsuleShape Finger(float z) => new CapsuleShape(new Vector3(0.2f, GridCenter.y, z), new Vector3(0.8f, GridCenter.y, z), 0.09f) { SourceId = 5 };
            for (float z = 0.085f; z >= -0.0301f; z -= 0.005f) off = Solve(s, m, new Shape[] { Finger(z) }, P(), out _);
            var far = new SphereShape(GridCenter + new Vector3(-1.2f, -1.2f, 0.3f), 0.1f) { SourceId = 9 };
            for (int f = 0; f < 5; f++) off = Solve(s, m, new Shape[] { far, Finger(-0.03f) }, P(), out _);
            for (int x = 10; x <= 30; x++)
                Assert.True(m.Pos[20 * N + x].z + off[20 * N + x].z < -0.1f, $"column {x} at {off[20 * N + x].z:F4}");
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

        /// <summary>A V-shaped trough opening up (+Z), like the cleavage: wall A (side 0) rises to −X with normal
        /// (1,0,1)/√2, wall B (side 1) to +X with normal (−1,0,1)/√2, 90° apart; the walls do not touch at the crease.</summary>
        private static TestMesh Cleavage()
        {
            int n = 30;
            var pos = new System.Collections.Generic.List<Vector3>(); var nrm = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>(); var side = new System.Collections.Generic.List<byte>();
            for (int w = 0; w < 2; w++)
            {
                float sx = w == 0 ? -1f : 1f;
                int b0 = pos.Count;
                for (int y = 0; y < n; y++)
                    for (int k = 0; k < n; k++)
                    {
                        float sd = (k + 0.5f) * Spacing;
                        pos.Add(new Vector3(sx * sd / Mathf.Sqrt(2f), y * Spacing, sd / Mathf.Sqrt(2f)));
                        nrm.Add(new Vector3(-sx, 0f, 1f).normalized);
                        side.Add((byte)w);
                    }
                for (int y = 0; y + 1 < n; y++)
                    for (int k = 0; k + 1 < n; k++)
                    {
                        int a = b0 + y * n + k, b = a + 1, c = a + n, d = c + 1;
                        tris.AddRange(new[] { a, b, c, b, d, c });
                    }
            }
            var m = new TestMesh { Pos = pos.ToArray(), Nrm = nrm.ToArray(), Tris = tris.ToArray(), Side = side.ToArray() };
            m.Region = Enumerable.Range(0, m.Pos.Length).ToArray();
            m.Mask = Enumerable.Repeat(1f, m.Pos.Length).ToArray();
            return m;
        }

        // A hand pressed into the cleavage presses each breast into itself: the patch on each side has its own way in
        // (one way for both would push both walls straight down, the way the hand presses on balance).
        [Fact]
        public void Solver_ColliderInCleavage_EachSidePressedIntoItself()
        {
            var m = Cleavage();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
            float y0 = 15 * Spacing;
            // r 20 mm, 5 mm into both walls (centre 15 mm from each).
            var sphere = new SphereShape(new Vector3(0f, y0, 0.15f * Mathf.Sqrt(2f)), 0.2f);
            var off = new Vector3[m.Pos.Length];
            for (int f = 0; f < 10; f++) s.Solve(m.Pos, m.Nrm, new Shape[] { sphere }, P(), off);
            for (int w = 0; w < 2; w++)
            {
                int i = w * 30 * 30 + 15 * 30 + 3; // on wall w, level with the sphere, near the crease
                var into = -m.Nrm[i];
                Assert.True(off[i].magnitude > 0.02f, $"wall {w}: {off[i].magnitude}");
                Assert.True(Vector3.Dot(off[i].normalized, into) > 0.95f, $"wall {w}: {off[i].ToString("F3")} vs {into.ToString("F3")}");
            }
        }

        // Placed in one go with its axis behind the skin (a pose loaded with a finger deep in the breast): its nearest
        // surface lies in front of the skin, but it came from outside. It is moved back out to where it just touches
        // and eased in from there, so the skin ends up pressed in behind it, not pulled out in front of it.
        [Fact]
        public void Solver_ColliderPlacedDeepAtOnce_PressedInFromOutside()
        {
            var (m, _, s) = GridSetup();
            var finger = new CapsuleShape(new Vector3(0.2f, GridCenter.y, -0.03f), new Vector3(0.8f, GridCenter.y, -0.03f), 0.09f);
            var off = Solve(s, m, new Shape[] { finger }, P(), out _);
            Assert.True(s.EasingIn);
            Assert.True(off[20 * N + 20].magnitude < 0.03f, "first frame: just touching, " + off[20 * N + 20].ToString("F3"));
            for (int f = 0; f < 100 && s.EasingIn; f++) off = Solve(s, m, new Shape[] { finger }, P(), out _);
            Assert.False(s.EasingIn);
            for (int f = 0; f < 10; f++) off = Solve(s, m, new Shape[] { finger }, P(), out _);
            int c = 20 * N + 20;
            Assert.True(s.RawPush[c].z < 0f, "push " + s.RawPush[c].ToString("F3"));
            Assert.True(off[c].z < -0.1f, "offset " + off[c].ToString("F3"));
        }

        // A hand's capsules share one source; one of them leaving the gathered area (a finger lifted out of reach) does
        // not make another look like it jumped there (keyed by their order, the next took its key and seemed to move
        // 30 mm: a pose change began on a still scene).
        [Fact]
        public void Solver_SiblingShapeLeaves_OthersKeepTheirIdentity()
        {
            var (m, _, s) = GridSetup();
            var far = new CapsuleShape(new Vector3(0.2f, GridCenter.y + 0.3f, 0.085f), new Vector3(0.8f, GridCenter.y + 0.3f, 0.085f), 0.09f) { SourceId = 7, Part = 0 };
            var near = new CapsuleShape(new Vector3(0.2f, GridCenter.y, 0.085f), new Vector3(0.8f, GridCenter.y, 0.085f), 0.09f) { SourceId = 7, Part = 1 };
            for (int f = 0; f < 5; f++) Solve(s, m, new Shape[] { far, near }, P(), out _);
            Assert.False(s.EasingIn);
            Solve(s, m, new Shape[] { near }, P(), out _);
            Assert.False(s.EasingIn);
        }

        // A pose loaded over one in which the arm already touched the breast: the arm jumps deep in one frame. It is
        // eased in like one arriving fresh (in game the breast tore open along the forearm).
        [Fact]
        public void Solver_TouchingColliderJumpsDeep_EasedIn()
        {
            var (m, _, s) = GridSetup();
            CapsuleShape At(float y, float z) => new CapsuleShape(new Vector3(0.2f, y, z), new Vector3(0.8f, y, z), 0.09f);
            for (int f = 0; f < 5; f++) Solve(s, m, new Shape[] { At(GridCenter.y + 0.3f, 0.085f) }, P(), out _); // resting on the skin 30 mm away, 0.5 mm in
            Assert.False(s.EasingIn);
            var off = Solve(s, m, new Shape[] { At(GridCenter.y, -0.03f) }, P(), out _);
            Assert.True(s.EasingIn);
            int c = 20 * N + 20;
            Assert.True(off[c].magnitude < 0.03f, "jump frame: " + off[c].ToString("F3"));
            for (int f = 0; f < 100 && s.EasingIn; f++) off = Solve(s, m, new Shape[] { At(GridCenter.y, -0.03f) }, P(), out _);
            for (int f = 0; f < 10; f++) off = Solve(s, m, new Shape[] { At(GridCenter.y, -0.03f) }, P(), out _);
            Assert.True(s.RawPush[c].z < 0f, "push " + s.RawPush[c].ToString("F3"));
            Assert.True(off[c].z < -0.1f, "offset " + off[c].ToString("F3"));
        }

        // Pressed in a few millimetres in one frame (a hand moving fast) it is not eased: only a collider deeper than
        // half its radius is.
        [Fact]
        public void Solver_ColliderArrivingShallow_NotEased()
        {
            var (m, _, s) = GridSetup();
            Solve(s, m, new[] { PressingSphere() }, P(), out _); // 5 mm into a 20 mm sphere
            Assert.False(s.EasingIn);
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
    public partial class RealBodySolverTests
    {
        [RealDataFact]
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
            for (int f = 0; f < 30; f++) s.Solve(regionPos, regionNrm, new Shape[] { sphere }, new SquishParams { BulgeShare = 0.5f }, off); // eased in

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
        [RealDataFact]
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
        /// frame) to <paramref name="depthMm"/> beyond the nipple tip.</summary>
        private static (float stretch, int flipped) DeepCapsule(float depthMm) =>
            PressedDeep(depthMm, 0.2f, (c, dir, across) => new CapsuleShape(c - across * 0.8f, c + across * 0.8f, 0.2f), "nipple");

        /// <summary>Real body, L breast: a skin point and its outward normal at the nipple, on the outer side of the
        /// breast level with the nipple, under the breast below the nipple, or in the fold under the breast (where
        /// the underside, facing down, meets the chest, facing forward; the direction is then out of the fold).</summary>
        private static (Vector3 at, Vector3 dir) Spot(TestMesh m, RegionTopology t, Vector3[] regionPos, Vector3[] regionNrm, string where)
        {
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"]; var root = m.Bones["cf_J_Mune00_s_L"];
            if (where == "nipple") return (nip, (nip - root).normalized);
            var lateral = new Vector3(Mathf.Sign(root.x), 0f, 0f);
            int best = -1;
            if (where == "fold")
            {
                // Between the underside's normal (down and forward) and the chest's (forward).
                var outOfFold = new Vector3(0f, -0.53f, 0.85f).normalized;
                for (int i = 0; i < t.Count; i++)
                {
                    if (m.Mask[i] < 0.9f || Mathf.Abs(regionPos[i].x - nip.x) > 0.04f || regionPos[i].y > nip.y - 0.3f) continue;
                    if (best < 0 || Vector3.Dot(regionNrm[i], outOfFold) > Vector3.Dot(regionNrm[best], outOfFold)) best = i;
                }
                return (regionPos[best], outOfFold);
            }
            for (int i = 0; i < t.Count; i++)
            {
                if (m.Mask[i] < 0.9f) continue;
                if (where == "side")
                {
                    if (Mathf.Abs(regionPos[i].y - nip.y) > 0.3f || Vector3.Dot(regionPos[i] - root, lateral) < 0f) continue;
                    if (best < 0 || Vector3.Dot(regionPos[i], lateral) > Vector3.Dot(regionPos[best], lateral)) best = i;
                }
                else
                {
                    // Under the breast: below the nipple, facing down.
                    if (Mathf.Abs(regionPos[i].x - nip.x) > 0.2f || regionNrm[i].y > -0.5f || regionPos[i].y > nip.y) continue;
                    if (best < 0 || Mathf.Abs(regionPos[i].x - nip.x) + Mathf.Abs(regionNrm[i].y + 1f) < Mathf.Abs(regionPos[best].x - nip.x) + Mathf.Abs(regionNrm[best].y + 1f)) best = i;
                }
            }
            return (regionPos[best], regionNrm[best]);
        }

        /// <summary>A shape of radius <paramref name="radius"/> touching the L breast (at the nipple, or on the outer side
        /// of the breast), pressed in along the skin normal step by step (1 mm per frame) to <paramref name="depthMm"/>
        /// beyond first touch, then held 20 frames. Returns the worst edge stretch (new length / rest length; shortening
        /// is fine, a nipple pressed flat shortens) and the number of triangles more than 15 mm from the nipple whose
        /// normal flipped (a fold).</summary>
        private static (float stretch, int flipped) PressedDeep(float depthMm, float radius,
            System.Func<Vector3, Vector3, Vector3, Shape> make, string where, bool atOnce = false)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) }; // as in game
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"];
            var (at, dir) = Spot(m, t, regionPos, regionNrm, where);
            var across = Vector3.Cross(dir, Vector3.up).normalized;
            var off = new Vector3[t.Count];
            var p = new SquishParams();
            for (float d = atOnce ? depthMm : 0f; d <= depthMm; d += 1f)
                s.Solve(regionPos, regionNrm, new[] { make(at + dir * (radius - d / 100f), dir, across) }, p, off);
            for (int f = 0; f < (atOnce ? 60 : 20); f++)
                s.Solve(regionPos, regionNrm, new[] { make(at + dir * (radius - depthMm / 100f), dir, across) }, p, off);
            return Sheet(t, regionPos, off, nip);
        }

        /// <summary>The worst edge stretch (new length / rest length; shortening is fine, a nipple pressed flat shortens)
        /// and the number of triangles more than 15 mm from the nipple folded over (normal turned by more than 120°; skin
        /// wrapping round a collider turns by up to about 90° plus its own slope). Slivers (nearly collinear corners)
        /// are left out: their normal says nothing.</summary>
        internal static (float stretch, int flipped) Sheet(RegionTopology t, Vector3[] regionPos, Vector3[] off, Vector3 nip)
        {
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
                float l2 = (pb - pa).sqrMagnitude + (pc - pb).sqrMagnitude + (pa - pc).sqrMagnitude;
                bool sliver = 2f * Mathf.Sqrt(3f) * nRest.magnitude / l2 < 0.2f; // 1 for an equilateral triangle
                if (!nippleArea && !sliver && nNow.sqrMagnitude > 1e-18f && Vector3.Dot(nRest.normalized, nNow.normalized) < -0.5f) flipped++;
            }
            return (worst, flipped);
        }

        // An arm pressed slowly deeper than it is thick: the skin is squeezed in front of it, but stays a smooth sheet
        // (in game a capsule 41 mm deep crumpled the breast into facets and tore the nipple into a star: skin points
        // just above and below the capsule's axis took the nearest way out, which turned from "into the body" to "over /
        // under the capsule" as the axis reached their depth).
        [RealDataFact]
        public void RealBody_CapsulePressedDeep_SkinStaysASmoothSheet()
        {
            foreach (var depth in new[] { 15f, 20f, 30f })
            {
                var (stretch, flipped) = DeepCapsule(depth);
                Assert.True(stretch < 3f, $"{depth} mm: stretch {stretch:F1}");
                Assert.True(flipped < 5, $"{depth} mm: flipped {flipped}");
            }
        }

        // A pose loaded with a forearm across the breast, already deep in it (posed without squish). Placed there at
        // once, the skin in front of the collider's axis took its nearest surface (in front of it), the skin around went
        // behind it, and the sheet tore (30 mm: stretch 61x). It is eased in from outside instead, like pressed slowly.
        [RealDataFact]
        public void RealBody_ArmPlacedDeepAtOnce_SkinStaysASmoothSheet()
        {
            foreach (var depth in new[] { 30f, 50f })
            {
                var (stretch, flipped) = PressedDeep(depth, 0.3f, (c, dir, across) => new CapsuleShape(c - across * 1.2f, c + across * 1.2f, 0.3f), "nipple", atOnce: true);
                Assert.True(stretch < 3f, $"{depth} mm: stretch {stretch:F1}");
                Assert.True(flipped < 5, $"{depth} mm: flipped {flipped}");
            }
        }

        // A fingertip (r 9 mm) poked 20 mm into the side of the breast: the skin wraps around the tip instead of closing
        // over it.
        [RealDataFact]
        public void RealBody_FingerPokedDeep_SkinStaysASmoothSheet()
        {
            foreach (var depth in new[] { 9f, 14f, 20f })
            {
                var (stretch, flipped) = PressedDeep(depth, 0.09f, (c, dir, across) => new SphereShape(c, 0.09f), "side");
                Assert.True(stretch < 3f, $"{depth} mm: stretch {stretch:F1}");
                Assert.True(flipped < 5, $"{depth} mm: flipped {flipped}");
            }
        }

        // An arm (r 30 mm) lying under the breast, pressed up into it deeper than it is thick: the underside wraps around
        // it, the skin does not close over it.
        [RealDataFact]
        public void RealBody_ArmPressedUpDeep_SkinStaysASmoothSheet()
        {
            foreach (var depth in new[] { 20f, 35f })
            {
                var (stretch, flipped) = PressedDeep(depth, 0.3f, (c, dir, across) => new CapsuleShape(c - across * 0.8f, c + across * 0.8f, 0.3f), "below");
                Assert.True(stretch < 3f, $"{depth} mm: stretch {stretch:F1}");
                Assert.True(flipped < 5, $"{depth} mm: flipped {flipped}");
            }
        }

        // An arm (r 15 mm) lying in the fold under the breast, pressed into it: the underside and the chest below are
        // each pressed in, neither is dragged across the other or over the arm.
        [RealDataFact]
        public void RealBody_ArmPressedIntoFold_SkinStaysASmoothSheet()
        {
            foreach (var depth in new[] { 10f, 20f })
            {
                var (stretch, flipped) = PressedDeep(depth, 0.15f, (c, dir, across) => new CapsuleShape(c - across * 0.8f, c + across * 0.8f, 0.15f), "fold");
                Assert.True(stretch < 3f, $"{depth} mm: stretch {stretch:F1}");
                Assert.True(flipped < 5, $"{depth} mm: flipped {flipped}");
            }
        }

        // A forearm (r 25 mm) pressed 55 mm into the breast in front of the nipple (deeper than it is thick: the dent
        // wraps it), then dragged through it, 8 or 12 mm a frame. The skin below it, carried in by the dent around the
        // arm, comes into its reach: taken at its rest point, in front of the arm, it jumped 30 mm back out in front of
        // it while its neighbours stayed carried behind it, and the sheet tore along the arm (stretch 7.8 / 6.2 down,
        // 3.1 / 4.7 up). Now 3.4 / 3.6 down, 3.1 / 4.7 up: what is left are 1 mm edges of the nipple trailing behind the
        // arm, carried 42 and 48 mm. The folded triangles (up to 10) lie at the breast's base, far from the arm; the
        // 55 mm dent folds them before the arm moves at all.
        [RealDataTheory]
        [InlineData(8f, "down")]
        [InlineData(12f, "down")]
        [InlineData(8f, "up")]
        [InlineData(12f, "up")]
        public void RealBody_ArmDraggedThroughTheBreast_SkinStaysASmoothSheet(float step, string way)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
            var pos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var nrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"]; var root = m.Bones["cf_J_Mune00_s_L"];
            var dir = (nip - root).normalized;
            var across = Vector3.Cross(dir, Vector3.up).normalized;
            var move = way == "down" ? Vector3.down : Vector3.up;
            const float r = 0.25f, depth = 0.55f;
            Shape Arm(float d, float along) { var c = nip + dir * (r - d) + move * along; return new CapsuleShape(c - across * 1.2f, c + across * 1.2f, r); }
            var off = new Vector3[t.Count];
            var p = new SquishParams();
            for (float d = 0f; d <= depth + 1e-4f; d += 0.01f) s.Solve(pos, nrm, new[] { Arm(d, 0f) }, p, off);
            float worst = 1f; int worstFlip = 0;
            for (float a = step / 100f; a <= 1.2f; a += step / 100f)
            {
                s.Solve(pos, nrm, new[] { Arm(depth, a) }, p, off);
                var (st, fl) = Sheet(t, pos, off, nip);
                worst = Mathf.Max(worst, st); worstFlip = System.Math.Max(worstFlip, fl);
            }
            Assert.True(worst < 5f && worstFlip < 12, $"stretch {worst:F1}, flipped {worstFlip}");
        }

        // A fingertip pressed 8 mm and stroked 40 mm across the side of the breast (2 mm per frame): the dent travels
        // with it, the skin neither tears nor folds on the way, and nothing is left behind once it has passed.
        [RealDataFact]
        public void RealBody_FingerStrokedAcross_DentTravelsCleanly()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var nip = m.Bones["cf_J_Mune_Nip02_s_L"];
            var (at, dir) = Spot(m, t, regionPos, regionNrm, "side");
            var p = new SquishParams();
            var off = new Vector3[t.Count];
            float worst = 1f; int worstFlip = 0;
            for (int f = 0; f <= 20; f++)
            {
                // Down the side of the breast, following its curve roughly: the probe stays 8 mm deep below the skin
                // point nearest its path.
                var along = at + Vector3.down * (f * 0.02f);
                int near = 0;
                for (int i = 1; i < t.Count; i++) if ((regionPos[i] - along).sqrMagnitude < (regionPos[near] - along).sqrMagnitude) near = i;
                var tip = new SphereShape(regionPos[near] + regionNrm[near] * (0.09f - 0.08f), 0.09f);
                s.Solve(regionPos, regionNrm, new Shape[] { tip }, p, off);
                var (st, fl) = Sheet(t, regionPos, off, nip);
                worst = Mathf.Max(worst, st); worstFlip = System.Math.Max(worstFlip, fl);
            }
            Assert.True(worst < 3f, $"stretch {worst:F1}");
            Assert.True(worstFlip < 5, $"flipped {worstFlip}");
            // Where the stroke started, the skin is back near rest (the dent moved on).
            int start = 0;
            for (int i = 1; i < t.Count; i++) if ((regionPos[i] - at).sqrMagnitude < (regionPos[start] - at).sqrMagnitude) start = i;
            Assert.True(off[start].magnitude < 0.03f, $"left behind {off[start].magnitude * 100f:F1} mm");
        }

        // The give-way force is how the collider presses the skin: to its nearest surface (a collider pushes along its
        // normal), not the way the dent carries the skin along its contact patch. Read from that, an arm from below
        // pushed the breast back into the chest by as much as up, an arm from behind 60 % more to the middle.
        [RealDataFact]
        public void RealBody_RawPush_IsThePushToTheNearestSurface()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask);
            var regionPos = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Pos[v]));
            var regionNrm = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(m.Region, v => m.Nrm[v].normalized));
            var (at, dir) = Spot(m, t, regionPos, regionNrm, "below");
            var across = Vector3.Cross(dir, Vector3.up).normalized;
            var p = new SquishParams();
            var off = new Vector3[t.Count];
            CapsuleShape cap = null!;
            for (float d = 0f; d <= 20f; d += 1f)
            {
                var c = at + dir * (0.3f - d / 100f);
                cap = new CapsuleShape(c - across * 0.8f, c + across * 0.8f, 0.3f);
                s.Solve(regionPos, regionNrm, new Shape[] { cap }, p, off);
            }
            var gp = new Vector3[t.GroupCount];
            t.Gather(regionPos, gp);
            int n = 0, passed = 0;
            for (int g = 0; g < t.GroupCount; g++)
            {
                if (s.RawPush[g] == Vector3.zero) continue;
                Assert.True(cap.Push(gp[g], p.Skin, out var near));
                var nearest = near - gp[g];
                n++;
                // Where the collider has passed the skin (just under its axis) its nearest surface lies in front: there
                // the push is the way the skin went.
                if (Vector3.Dot(nearest, s.RawPush[g]) <= 0f) { passed++; continue; }
                Assert.True((s.RawPush[g] - nearest).magnitude < 1e-4f, $"group {g}: push {s.RawPush[g].ToString("F4")}, nearest {nearest.ToString("F4")}");
            }
            Assert.True(n > 20, n.ToString());
            Assert.True(passed < n / 10, $"{passed} of {n} passed");
        }

        // A large sphere held on the nipple: the nipple's sides (whose own normals point sideways) are pressed back with
        // the areola, not into each other, for as long as the press is held.
        [RealDataFact]
        public void RealBody_SphereHeldOnNipple_NippleStaysWhole()
        {
            var (stretch, _) = PressedDeep(15f, 0.3f, (c, dir, across) => new SphereShape(c, 0.3f), "nipple");
            Assert.True(stretch < 3f, $"stretch {stretch:F1}");
        }

        // A fingertip on the nipple pulls the areola and the breast around it in, as it does on the side of the breast
        // (it stopped at the nipple: the finely meshed nipple handed almost nothing to the coarser skin around it).
        [RealDataFact]
        public void RealBody_FingerOnNipple_SurroundingSkinFollowsLikeOnTheSide()
        {
            var side = RealFingerProfile(false);
            var nipple = RealFingerProfile(true);
            Assert.True(side[1] > 0.008f, "side 5–10 mm: " + side[1]);
            Assert.True(nipple[1] > 0.4f * side[1], $"nipple 5–10 mm {nipple[1] * 100f:F2} mm vs side {side[1] * 100f:F2} mm");
            Assert.True(nipple[2] > 0.4f * side[2], $"nipple 10–20 mm {nipple[2] * 100f:F2} mm vs side {side[2] * 100f:F2} mm");
        }

        [RealDataFact]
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

        /// <summary>Reads a state dumped in game (dev job "dump"): positions, normals, colliders (with their source ids
        /// where the dump has them) and the settings.</summary>
        private static string DataPath(string file) => System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "Data", file);

        private static (Vector3[] pos, Vector3[] nrm, System.Collections.Generic.List<Shape> shapes, SquishParams p) ReadDump(string file) =>
            ParseDump(System.IO.File.ReadLines(DataPath(file)));

        /// <summary>A transition recorded in game frame by frame (dev job "record"), gzipped, frames separated by "F". A
        /// frame without skin positions keeps the last frame's (they change little; stored every few frames).</summary>
        private static System.Collections.Generic.List<(Vector3[] pos, Vector3[] nrm, System.Collections.Generic.List<Shape> shapes, SquishParams p)> ReadRecording(string file)
        {
            var frames = new System.Collections.Generic.List<(Vector3[] pos, Vector3[] nrm, System.Collections.Generic.List<Shape> shapes, SquishParams p)>();
            using var z = new System.IO.Compression.GZipStream(System.IO.File.OpenRead(DataPath(file)), System.IO.Compression.CompressionMode.Decompress);
            using var r = new System.IO.StreamReader(z);
            var lines = new System.Collections.Generic.List<string>();
            for (string? l = r.ReadLine(); ; l = r.ReadLine())
            {
                if (l == null || l == "F")
                {
                    if (lines.Count > 0)
                    {
                        var f = ParseDump(lines);
                        if (f.pos.Length == 0 && frames.Count > 0) f = (frames[frames.Count - 1].pos, frames[frames.Count - 1].nrm, f.shapes, f.p);
                        frames.Add(f);
                    }
                    lines.Clear();
                    if (l == null) break;
                }
                else lines.Add(l);
            }
            return frames;
        }

        private static (Vector3[] pos, Vector3[] nrm, System.Collections.Generic.List<Shape> shapes, SquishParams p) ParseDump(System.Collections.Generic.IEnumerable<string> lines)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var pos = new System.Collections.Generic.List<Vector3>();
            var nrm = new System.Collections.Generic.List<Vector3>();
            var shapes = new System.Collections.Generic.List<Shape>();
            var p = new SquishParams();
            float F(string x) => float.Parse(x, inv);
            foreach (var line in lines)
            {
                var a = line.Split(' ');
                switch (a[0])
                {
                    case "M": p.Skin = F(a[1]); p.MaxDepth = F(a[2]); p.Softness = F(a[3]); p.BulgeShare = F(a[4]); break;
                    case "P": pos.Add(new Vector3(F(a[1]), F(a[2]), F(a[3]))); nrm.Add(new Vector3(F(a[4]), F(a[5]), F(a[6]))); break;
                    case "S": shapes.Add(new SphereShape(new Vector3(F(a[1]), F(a[2]), F(a[3])), F(a[4])) { SourceId = a.Length > 5 ? int.Parse(a[5], inv) : 0, Part = a.Length > 6 ? int.Parse(a[6], inv) : -1 }); break;
                    case "C": shapes.Add(new CapsuleShape(new Vector3(F(a[1]), F(a[2]), F(a[3])), new Vector3(F(a[4]), F(a[5]), F(a[6])), F(a[7])) { SourceId = a.Length > 8 ? int.Parse(a[8], inv) : 0, Part = a.Length > 9 ? int.Parse(a[9], inv) : -1 }); break;
                }
            }
            return (pos.ToArray(), nrm.ToArray(), shapes, p);
        }

        /// <summary>Replays states dumped in game one after the other (a pose loaded over another), each held for
        /// <paramref name="frames"/> frames (warm-started like in game). Returns, for the last, the worst edge stretch per
        /// breast and its distance to that breast's nipple.</summary>
        private static string Replay(string file, int frames, out float worst, out int torn, out int folded) =>
            Replay(new[] { file }, frames, out worst, out torn, out folded);

        /// <summary>The colliders on the way from one dumped pose to the next (<paramref name="k"/> from 0 to 1), matched by
        /// source and their order within it: those in both move, the others are there only at the end.</summary>
        private static System.Collections.Generic.List<Shape> Between(System.Collections.Generic.List<Shape> a, System.Collections.Generic.List<Shape> b, float k)
        {
            int[] Keys(System.Collections.Generic.List<Shape> l)
            {
                var c = new System.Collections.Generic.Dictionary<int, int>(); var r = new int[l.Count];
                for (int i = 0; i < l.Count; i++) { c.TryGetValue(l[i].SourceId, out int o); c[l[i].SourceId] = o + 1; r[i] = l[i].SourceId * 64 + o; }
                return r;
            }
            var ka = Keys(a); var kb = Keys(b);
            var res = new System.Collections.Generic.List<Shape>();
            for (int j = 0; j < b.Count; j++)
            {
                int i = System.Array.IndexOf(ka, kb[j]);
                if (i < 0) { if (k >= 1f) res.Add(b[j]); continue; }
                if (a[i] is CapsuleShape ca && b[j] is CapsuleShape cb)
                    res.Add(new CapsuleShape(Vector3.Lerp(ca.A, cb.A, k), Vector3.Lerp(ca.B, cb.B, k), Mathf.Lerp(ca.Radius, cb.Radius, k)) { SourceId = cb.SourceId });
                else if (a[i] is SphereShape sa && b[j] is SphereShape sb)
                    res.Add(new SphereShape(Vector3.Lerp(sa.Center, sb.Center, k), Mathf.Lerp(sa.Radius, sb.Radius, k)) { SourceId = sb.SourceId });
                else res.Add(b[j]);
            }
            return res;
        }

        /// <param name="arrive">Frames the colliders take from one pose to the next (Studio moves the arms over a few).</param>
        private static string Replay(string[] files, int frames, out float worst, out int torn, out int folded, int arrive = 1)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
            var off = new Vector3[t.Count];
            Vector3[] P = new Vector3[0];
            System.Collections.Generic.List<Shape>? before = null;
            foreach (var file in files)
            {
                var (pos, N, shapes, p) = ReadDump(file);
                Assert.Equal(t.Count, pos.Length);
                P = pos;
                for (int f = 0; f < frames; f++)
                    s.Solve(P, N, before != null && f < arrive ? Between(before, shapes, (f + 1f) / arrive) : shapes, p, off);
                before = shapes;
            }
            return Measure(m, t, P, off, out worst, out torn, out folded);
        }

        /// <summary>Replays a recorded transition: the first frame held (settled there), then frame by frame, then the
        /// last held.</summary>
        private static string ReplayRecording(string file, int hold, out float worst, out int torn, out int folded, int[]? tornSide = null, int[]? foldedSide = null)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
            var off = new Vector3[t.Count];
            var frames = ReadRecording(file);
            for (int i = 0; i < frames.Count; i++)
            {
                var (P, N, shapes, p) = frames[i];
                Assert.Equal(t.Count, P.Length);
                int reps = i == 0 || i == frames.Count - 1 ? hold : 1;
                for (int r = 0; r < reps; r++) s.Solve(P, N, shapes, p, off);
            }
            return Measure(m, t, frames[frames.Count - 1].pos, off, out worst, out torn, out folded, tornSide, foldedSide);
        }

        private static string Measure(TestMesh m, RegionTopology t, Vector3[] P, Vector3[] off, out float worst, out int torn, out int folded, int[]? tornSide = null, int[]? foldedSide = null)
        {
            // The nipples where the pose put them: the region vertex nearest each nipple bone at rest.
            var nips = new[] { "cf_J_Mune_Nip02_s_L", "cf_J_Mune_Nip02_s_R" }.Select(b =>
            {
                int best = 0; float bd = float.MaxValue;
                for (int i = 0; i < m.Region.Length; i++) { float d = (m.Pos[m.Region[i]] - m.Bones[b]).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
                return P[best];
            }).ToArray();
            var sb = new System.Text.StringBuilder();
            worst = 1f; torn = 0; folded = 0;
            for (int side = 0; side < 2; side++)
            {
                float w = 1f; Vector3 at = Vector3.zero; int n3 = 0, nf = 0;
                for (int k = 0; k + 2 < t.Triangles.Length; k += 3)
                {
                    int ga = t.Triangles[k], gb = t.Triangles[k + 1], gc = t.Triangles[k + 2];
                    int ia = t.Rep[ga], ib = t.Rep[gb], ic = t.Rep[gc];
                    if (m.Side[ia] != side) continue;
                    {
                        // Folded over: the normal turned by more than 120° (nipples left out: their tiny facets turn anyway).
                        var nr = Vector3.Cross(P[ib] - P[ia], P[ic] - P[ia]);
                        var nn = Vector3.Cross(P[ib] + off[ib] - P[ia] - off[ia], P[ic] + off[ic] - P[ia] - off[ia]);
                        float q = 2f * Mathf.Sqrt(3f) * nr.magnitude / ((P[ib] - P[ia]).sqrMagnitude + (P[ic] - P[ib]).sqrMagnitude + (P[ia] - P[ic]).sqrMagnitude);
                        if (q > 0.2f && (P[ia] - nips[side]).magnitude > 0.15f && Vector3.Dot(nr.normalized, nn.normalized) < -0.5f) nf++;
                    }
                    foreach (var (i0, i1) in new[] { (ia, ib), (ib, ic), (ic, ia) })
                    {
                        float l0 = (P[i1] - P[i0]).magnitude, l1 = (P[i1] + off[i1] - P[i0] - off[i0]).magnitude;
                        if (l0 < 0.01f) continue;
                        if (l1 / l0 > 3f) n3++;
                        if (l1 / l0 > w) { w = l1 / l0; at = P[i0]; }
                    }
                }
                worst = Mathf.Max(worst, w); torn += n3; folded += nf;
                if (tornSide != null) tornSide[side] = n3;
                if (foldedSide != null) foldedSide[side] = nf;
                sb.Append($"side {side}: worst stretch {w:F1} at {(at - nips[side]).magnitude * 100f:F0} mm from its nipple, {n3} edges > 3x, {nf} folded; ");
            }
            return sb.ToString();
        }

        // Pose 282 loaded over pose 276 (bent forward, the breasts squeezed between the upper arms), recorded in game
        // frame by frame: Studio moves the arms there over about 17 frames, fast at first (70 mm a frame), then slower;
        // the forearm never moves further in one frame than it is thick, swept through the breast and tore it open
        // along its lower edge (190 edges > 3x). All arms still moving are left out until they stopped.
        [RealDataFact]
        public void RealBody_Pose282AfterPose276_RecordedTransition_SkinStaysASmoothSheet()
        {
            var msg = ReplayRecording("pose276to282.rec.gz", 60, out _, out int torn, out int folded);
            Assert.True(torn < 10 && folded < 30, msg);
        }

        // Pose 282, then 001 (arms crossed under the breasts, the forearms up to 90 mm deep in them), then 282 again,
        // recorded in game frame by frame (skin positions every 8th frame). In game 282 ended torn at the nipple under
        // the forearm (1068 neighbour pairs stretched > 4x): a thigh collider entering the area shifted the shapes'
        // indices and held skin let go of the forearm; skin newly grazed at the forearm's flank was pinned beside skin
        // carried 14 mm in; skin the spread had carried into the forearm was put back out in front of it.
        [RealDataFact]
        public void RealBody_Pose282After001After282_RecordedChain_SkinStaysASmoothSheet()
        {
            var msg = ReplayRecording("pose282to001to282.rec.gz", 60, out _, out int torn, out int folded);
            Assert.True(torn < 10 && folded < 30, msg);
        }

        // Pose 282 (arms crossed over the breasts, posed without squish: the forearms lie up to 57 mm deep in them, Max
        // depth 60 mm), loaded fresh: the arms are eased in from outside, the breasts give way behind and beside them.
        // In game, without that, the breast tore open along a forearm and a flap stood out. Measured (edges > 3x /
        // folded triangles, left + right): main 154 / 41, placed deep 320 / 57, eased in 0 / 33 (the folds: skin
        // wrapped round the upper arm, which comes in at a slant, and the bulge beside it; hidden under the arm).
        [RealDataFact]
        public void RealBody_Pose282_Recorded_SkinStaysASmoothSheet()
        {
            var msg = Replay("pose282.txt", 60, out _, out int torn, out int folded);
            Assert.True(torn < 10 && folded < 40, msg);
        }

        // Pose 282 loaded over pose 001 (arms crossed under the breasts, already touching them): the arms jump into
        // the breasts and are eased in like on a fresh load (in game the breast was crumpled and the nipple torn).
        [RealDataFact]
        public void RealBody_Pose282AfterPose001_Recorded_SkinStaysASmoothSheet()
        {
            var msg = Replay(new[] { "pose001.txt", "pose282after001.txt" }, 60, out _, out int torn, out int folded);
            Assert.True(torn < 60 && folded < 30, msg);
        }

        // The same, the arms getting there over 3 frames (as a pose loads in Studio: they jump some centimetres a frame;
        // they are left out until they stop jumping, then eased in together).
        [RealDataFact]
        public void RealBody_Pose282AfterPose001_ArmsArriveOverFrames_SkinStaysASmoothSheet()
        {
            var msg = Replay(new[] { "pose001.txt", "pose282after001.txt" }, 60, out _, out int torn, out int folded, arrive: 3);
            Assert.True(torn < 60 && folded < 30, msg);
        }

        [RealDataFact]
        public void RealBody_Pose282Fresh_Recorded_SkinStaysASmoothSheet()
        {
            var msg = Replay("pose282after001.txt", 60, out _, out int torn, out int folded);
            Assert.True(torn < 60 && folded < 30, msg);
        }

        // An arm reaching across the body (pose 219, loaded fresh): its upper arm 24 mm deep in one breast, its hand round
        // the other's nipple, 8 mm deep. Eased in as one along the upper arm's way, the hand came in sideways along its
        // fingers: the skin under them went 30 mm in, its neighbours half a millimetre away 8 mm, and the nipple tore
        // (184 edges > 3x). The breast the hand holds is measured: the other one's nipple, beside the upper arm, creases
        // in the bulge (62 edges, a limit of its own).
        [RealDataFact]
        public void RealBody_Pose219Fresh_HandRoundTheNipple_SkinStaysASmoothSheet()
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SquishSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
            var off = new Vector3[t.Count];
            var (P, N, shapes, p) = ReadDump("pose219.txt");
            for (int f = 0; f < 60; f++) s.Solve(P, N, shapes, p, off);
            int[] torn = new int[2], folded = new int[2];
            var msg = Measure(m, t, P, off, out _, out _, out _, torn, folded);
            Assert.True(torn[0] < 30 && folded[0] < 15, msg);
        }

        // Pose 219 loaded over 001 and over 271, recorded in game frame by frame: Galatea moves the arms there over about
        // 30 frames (up to 75 mm a frame). The hand eased in sideways along the upper arm's way tore the nipple it holds
        // (190 and 216 edges > 3x). The breast the hand holds is measured (see the fresh load).
        [RealDataTheory]
        [InlineData("pose001to219.rec.gz")]
        [InlineData("pose271to219.rec.gz")]
        public void RealBody_Pose219_RecordedTransition_HandRoundTheNipple_SkinStaysASmoothSheet(string file)
        {
            int[] torn = new int[2], folded = new int[2];
            var msg = ReplayRecording(file, 30, out _, out _, out _, torn, folded);
            Assert.True(torn[0] < 30 && folded[0] < 15, msg);
        }

        // Pose 271 loaded over 219, arms crossed in front: an arm in one breast only, overlapping the other arm already
        // easing into the other breast, took that arm's way in (the breasts' normals 70° apart) and tore its nipple
        // (164 edges > 3x).
        [RealDataFact]
        public void RealBody_Pose271After219_CrossedArms_SkinStaysASmoothSheet()
        {
            var msg = Replay(new[] { "pose219.txt", "pose271after219.txt" }, 60, out _, out int torn, out int folded, arrive: 3);
            Assert.True(torn < 60 && folded < 30, msg);
        }

        [RealDataFact]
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

        [RealDataFact]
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
            // Settled first (the sphere lies deep and is eased in over the first frames), then the best of a few runs:
            // the other test classes run alongside and steal the CPU now and then (the mean of one run varied 0.8–1.4 ms).
            for (int i = 0; i < 60; i++) s.Solve(regionPos, regionNrm, shapes, new SquishParams(), off);
            double ms = double.MaxValue;
            for (int run = 0; run < 5; run++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) s.Solve(regionPos, regionNrm, shapes, new SquishParams(), off);
                ms = System.Math.Min(ms, sw.Elapsed.TotalMilliseconds / 20);
            }
            // The steady cost with deep contacts, eased arms and contact patches is 0.8–0.9 ms here (spec: the whole
            // step within 1.5 ms per character): this catches a regression by half, not the noise.
            Assert.True(ms < 1.2, $"solve {ms:F3} ms");
        }
    }
}
