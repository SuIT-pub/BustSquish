using System.Linq;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class RegionTopologyTests
    {
        private static RegionTopology Build(TestMesh m) => RegionTopology.Build(m.Pos, m.Tris, m.Region);

        [Fact]
        public void SplitVertices_AreWelded_AndShareNeighbors()
        {
            var m = TestMeshes.Grid(4, 3, 1f, splitColumn: 1);
            var t = Build(m);
            Assert.Equal(12, t.GroupCount);           // 15 vertices, 3 duplicates
            int orig = 1 * 4 + 1, copy = 12 + 1;      // (x=1, y=1) and its duplicate
            Assert.Equal(t.Group[orig], t.Group[copy]);
            var n = t.Neighbors[t.Group[orig]];
            Assert.Contains(t.Group[1 * 4 + 0], n);   // left neighbour (via the original)
            Assert.Contains(t.Group[1 * 4 + 2], n);   // right neighbour (via the duplicate)
        }

        [Fact]
        public void DistinctPositions_NeverWeld()
        {
            var m = TestMeshes.Hemisphere(0.6f, 24, 48); // no duplicate positions
            var t = Build(m);
            Assert.Equal(m.Pos.Length, t.GroupCount);
        }

        [Fact]
        public void Area_SumsToMeshArea()
        {
            var t = Build(TestMeshes.Grid(3, 3, 1f));
            Assert.Equal(4f, t.Area.Sum(), 4);
        }

        [Fact]
        public void FlatGrid_NormalsPointUp()
        {
            var m = TestMeshes.Grid(5, 5, 1f);
            var t = Build(m);
            var gp = new Vector3[t.GroupCount];
            t.Gather(m.Pos, gp);
            var gn = new Vector3[t.GroupCount];
            t.RecomputeNormals(gp, gn);
            foreach (var n in gn) Mat3Tests.Near(Vector3.forward, n);
        }

        [Fact]
        public void WeldedDuplicates_ShareOneGroupNormal()
        {
            var m = TestMeshes.Grid(4, 3, 1f, splitColumn: 1);
            m.Pos[1 * 4 + 2] += new Vector3(0, 0, 0.5f); // bend the surface so normals vary
            var t = Build(m);
            var gp = new Vector3[t.GroupCount];
            t.Gather(m.Pos, gp);
            var gn = new Vector3[t.GroupCount];
            t.RecomputeNormals(gp, gn);
            var perVertex = new Vector3[m.Pos.Length];
            t.Scatter(gn, perVertex);
            Assert.Equal(perVertex[1 * 4 + 1], perVertex[12 + 1]);
        }

        // The distance along the skin is the shortest path, so neighbours never differ by more than the edge between them,
        // also where a finely meshed patch (a nipple) meets coarse skin. (Summed along a breadth-first path by hop count,
        // neighbours on the fine patch were reached by different detours and the bulge ring tore the nipple.)
        [Fact]
        public void HopDistance_DistanceIsShortestPath_OnMixedResolution()
        {
            var radii = new[] { 0.02f, 0.04f, 0.06f, 0.08f, 0.1f, 0.12f, 0.14f, 0.16f, 0.18f, 0.2f, 0.5f, 1f, 1.5f, 2f };
            var m = TestMeshes.Disc(Vector3.zero, radii, 24);
            var t = Build(m);
            var gp = new Vector3[t.GroupCount];
            t.Gather(m.Pos, gp);
            var seeds = new bool[t.GroupCount];
            seeds[t.Group[1 + 13 * 24]] = true; // a vertex on the outermost ring
            var hops = new int[t.GroupCount];
            var dist = new float[t.GroupCount];
            t.HopDistance(seeds, 400, hops, gp, 10f, dist);
            for (int a = 0; a < t.GroupCount; a++)
                for (int k = t.NbStart[a]; k < t.NbStart[a + 1]; k++)
                {
                    int b = t.NbIdx[k];
                    float edge = (gp[b] - gp[a]).magnitude;
                    Assert.True(Mathf.Abs(dist[a] - dist[b]) <= edge + 1e-4f, $"{a}-{b}: {dist[a]:F3} vs {dist[b]:F3}, edge {edge:F3}");
                }
            // The far side of the fine centre is no further than around it plus straight across.
            Assert.True(dist[t.Group[1 + 13 * 24 + 12]] <= 4.2f, dist[t.Group[1 + 13 * 24 + 12]].ToString());
        }

        [Fact]
        public void HopDistance_CountsRings()
        {
            var t = Build(TestMeshes.Grid(5, 5, 1f));
            var seeds = new bool[t.GroupCount];
            seeds[t.Group[2 * 5 + 2]] = true;
            var hops = new int[t.GroupCount];
            t.HopDistance(seeds, 10, hops);
            Assert.Equal(0, hops[t.Group[2 * 5 + 2]]);
            Assert.Equal(1, hops[t.Group[2 * 5 + 3]]);
            Assert.Equal(2, hops[t.Group[2 * 5 + 4]]);
            // The grid triangulation (a,b,c / b,d,c) links (x+1,y) with (x,y+1), not (x,y) with (x+1,y+1).
            Assert.True(hops[t.Group[0]] >= 2 && hops[t.Group[0]] <= 4);
        }

        [Fact]
        public void NormalDelta_MatchesFullRecompute_AndIsZeroAwayFromMovedVertices()
        {
            var m = TestMeshes.Grid(9, 9, 1f);
            var t = Build(m);
            var gp = new Vector3[t.GroupCount];
            t.Gather(m.Pos, gp);
            var off = new Vector3[t.GroupCount];
            off[t.Group[4 * 9 + 4]] = new Vector3(0, 0, -0.4f);
            off[t.Group[4 * 9 + 5]] = new Vector3(0.1f, 0, -0.2f);
            var delta = new Vector3[t.GroupCount];
            t.NormalDelta(gp, off, delta);

            var rest = new Vector3[t.GroupCount];
            t.RecomputeNormals(gp, rest);
            var def = new Vector3[t.GroupCount];
            t.RecomputeNormals(gp.Select((p, g) => p + off[g]).ToArray(), def);
            for (int g = 0; g < t.GroupCount; g++) Mat3Tests.Near(def[g] - rest[g], delta[g], 1e-5f);
            Assert.Equal(Vector3.zero, delta[t.Group[0]]);
            Assert.NotEqual(Vector3.zero, delta[t.Group[3 * 9 + 4]]);
        }

        [RealDataFact]
        public void RealBody_RecomputedNormalsAgreeWithMeshNormals()
        {
            var m = TestMeshes.RealBody();
            var t = Build(m);
            var regionPos = m.Region.Select(v => m.Pos[v]).ToArray();
            var gp = new Vector3[t.GroupCount];
            t.Gather(regionPos, gp);
            var gn = new Vector3[t.GroupCount];
            t.RecomputeNormals(gp, gn);
            var mine = new Vector3[t.Count];
            t.Scatter(gn, mine);
            float mean = Enumerable.Range(0, t.Count).Average(i => Vector3.Dot(mine[i], m.Nrm[m.Region[i]].normalized));
            Assert.True(mean > 0.85f, "mean dot " + mean);
        }

        [RealDataFact]
        public void RealBody_SeamDuplicatesWeld_AndEachBreastIsOneSurface()
        {
            var m = TestMeshes.RealBody();
            var t = Build(m);
            Assert.Equal(m.Region.Length - 70, t.GroupCount);
            // Every group is reachable from the first one (one connected surface across both breasts and the halo).
            var seeds = new bool[t.GroupCount];
            seeds[0] = true;
            var hops = new int[t.GroupCount];
            t.HopDistance(seeds, int.MaxValue, hops);
            Assert.DoesNotContain(int.MaxValue, hops);
        }
    }
}
