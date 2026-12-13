using UnityEngine;
using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class SubdivisionTests
    {
        // Two triangles sharing edge 1-2: (0,1,2) and (2,1,3).
        private static readonly int[] Quad = { 0, 1, 2, 2, 1, 3 };

        [Fact]
        public void InsideTriangle_SplitsIntoFour_SharedEdgeGetsOneMidpoint()
        {
            var p = Subdivision.Plan(new[] { Quad }, 4, t => t == 0);
            // tri 0 split in 4; tri 1 has one split edge (1-2) -> 2 triangles (no T-junction).
            Assert.Equal(3, p.Midpoints.Count);              // edges 0-1, 1-2, 2-0
            Assert.Equal((4 + 2) * 3, p.Triangles[0].Length);
        }

        [Fact]
        public void NoTriangleInside_NothingChanges()
        {
            var p = Subdivision.Plan(new[] { Quad }, 4, t => false);
            Assert.Empty(p.Midpoints);
            Assert.Equal(Quad, p.Triangles[0]);
        }

        [Fact]
        public void BothInside_EveryEdgeSplitOnce()
        {
            var p = Subdivision.Plan(new[] { Quad }, 4, t => true);
            Assert.Equal(5, p.Midpoints.Count);              // 5 distinct edges
            Assert.Equal(8 * 3, p.Triangles[0].Length);
        }

        [Fact]
        public void MidpointIndices_FollowTheOldVertices()
        {
            var p = Subdivision.Plan(new[] { Quad }, 4, t => t == 0);
            foreach (int i in p.Triangles[0]) Assert.InRange(i, 0, 4 + p.Midpoints.Count - 1);
        }

        [Fact]
        public void Winding_IsKept()
        {
            // Triangle (0,1,2) counter-clockwise in the xy plane: every child must be counter-clockwise too.
            var pos = new[] { new UnityEngine.Vector3(0, 0, 0), new UnityEngine.Vector3(1, 0, 0), new UnityEngine.Vector3(0, 1, 0) };
            var p = Subdivision.Plan(new[] { new[] { 0, 1, 2 } }, 3, t => true);
            var all = new System.Collections.Generic.List<UnityEngine.Vector3>(pos);
            foreach (var m in p.Midpoints) all.Add((pos[m.A] + pos[m.B]) * 0.5f);
            var t2 = p.Triangles[0];
            for (int i = 0; i < t2.Length; i += 3)
            {
                var n = UnityEngine.Vector3.Cross(all[t2[i + 1]] - all[t2[i]], all[t2[i + 2]] - all[t2[i]]);
                Assert.True(n.z > 0f);
            }
        }

        [Fact]
        public void Grid_SomeChosen_AllChildrenKeepWinding_AndCoverTheSameArea()
        {
            // 4x4 vertex grid, 18 triangles, counter-clockwise; choose a scattered set (gives 1-, 2- and 3-split neighbours).
            var pos = new System.Collections.Generic.List<UnityEngine.Vector3>();
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) pos.Add(new UnityEngine.Vector3(x, y, 0));
            var tri = new System.Collections.Generic.List<int>();
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
            {
                int a = y * 4 + x, b = a + 1, c = a + 4, d = c + 1;
                tri.AddRange(new[] { a, b, d, a, d, c });
            }
            var chosen = new System.Collections.Generic.HashSet<int> { 0, 3, 8, 9, 13 };
            var p = Subdivision.Plan(new[] { tri.ToArray() }, 16, t => chosen.Contains(t));
            foreach (var m in p.Midpoints) pos.Add((pos[m.A] + pos[m.B]) * 0.5f);
            var t2 = p.Triangles[0];
            float area = 0f;
            for (int i = 0; i < t2.Length; i += 3)
            {
                var n = UnityEngine.Vector3.Cross(pos[t2[i + 1]] - pos[t2[i]], pos[t2[i + 2]] - pos[t2[i]]);
                Assert.True(n.z > 1e-6f);
                area += n.z * 0.5f;
            }
            Assert.Equal(9f, area, 4);
        }

        [Fact]
        public void Sink_MovesOnlyTheAddedVerticesInwardAlongTheirNormal()
        {
            var v = new[] { new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0.5f, 0f, 0f) };
            var n = new[] { Vector3.up, Vector3.up, new Vector3(0f, 2f, 0f) };
            Subdivision.Sink(v, n, 2, 0.01f);
            Assert.Equal(Vector3.zero, v[0]);
            Assert.Equal(new Vector3(1f, 0f, 0f), v[1]);
            Assert.Equal(-0.01f, v[2].y, 6);
        }
    }
}
