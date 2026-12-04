using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>The breast region as a surface of weld groups: vertices at the same rest position (UV/normal seams)
    /// form one group, so the solver moves them together and the seam never tears. Neighbours, areas and triangles
    /// are per group.</summary>
    public sealed class RegionTopology
    {
        public const float WeldQuantum = 1e-4f;

        /// <summary>Region vertices.</summary>
        public int Count { get; private set; }
        public int GroupCount { get; private set; }
        /// <summary>Per region vertex: its group.</summary>
        public int[] Group = new int[0];
        /// <summary>Per group: the first region vertex in it.</summary>
        public int[] Rep = new int[0];
        public int[][] Neighbors = new int[0][];
        /// <summary>Per group: one third of the adjacent triangle areas.</summary>
        public float[] Area = new float[0];
        /// <summary>Group triplets of the triangles fully inside the region.</summary>
        public int[] Triangles = new int[0];

        public static RegionTopology Build(Vector3[] meshRestPositions, int[] meshTriangles, int[] regionVertices)
        {
            var t = new RegionTopology { Count = regionVertices.Length };
            var local = new Dictionary<int, int>(regionVertices.Length);
            for (int i = 0; i < regionVertices.Length; i++) local[regionVertices[i]] = i;

            var byKey = new Dictionary<long, int>();
            t.Group = new int[t.Count];
            var reps = new List<int>();
            for (int i = 0; i < t.Count; i++)
            {
                var p = meshRestPositions[regionVertices[i]];
                long k = Key(p);
                if (!byKey.TryGetValue(k, out int g)) { g = reps.Count; byKey[k] = g; reps.Add(i); }
                t.Group[i] = g;
            }
            t.Rep = reps.ToArray();
            t.GroupCount = reps.Count;

            var nb = new HashSet<int>[t.GroupCount];
            for (int g = 0; g < t.GroupCount; g++) nb[g] = new HashSet<int>();
            t.Area = new float[t.GroupCount];
            var tris = new List<int>();
            for (int i = 0; i + 2 < meshTriangles.Length; i += 3)
            {
                if (!local.TryGetValue(meshTriangles[i], out int a) || !local.TryGetValue(meshTriangles[i + 1], out int b)
                    || !local.TryGetValue(meshTriangles[i + 2], out int c)) continue;
                int ga = t.Group[a], gb = t.Group[b], gc = t.Group[c];
                if (ga == gb || gb == gc || ga == gc) continue;
                tris.Add(ga); tris.Add(gb); tris.Add(gc);
                nb[ga].Add(gb); nb[ga].Add(gc); nb[gb].Add(ga); nb[gb].Add(gc); nb[gc].Add(ga); nb[gc].Add(gb);
                var pa = meshRestPositions[meshTriangles[i]];
                float area = 0.5f * Vector3.Cross(meshRestPositions[meshTriangles[i + 1]] - pa, meshRestPositions[meshTriangles[i + 2]] - pa).magnitude;
                t.Area[ga] += area / 3f; t.Area[gb] += area / 3f; t.Area[gc] += area / 3f;
            }
            t.Triangles = tris.ToArray();
            t.Neighbors = new int[t.GroupCount][];
            for (int g = 0; g < t.GroupCount; g++) { t.Neighbors[g] = new int[nb[g].Count]; nb[g].CopyTo(t.Neighbors[g]); }
            return t;
        }

        private static long Key(Vector3 p)
        {
            long x = (long)Mathf.Round(p.x / WeldQuantum), y = (long)Mathf.Round(p.y / WeldQuantum), z = (long)Mathf.Round(p.z / WeldQuantum);
            return (x * 73856093L) ^ (y * 19349663L) ^ (z * 83492791L);
        }

        /// <summary>Per region vertex → per group (the group's first vertex).</summary>
        public void Gather(Vector3[] perVertex, Vector3[] perGroup)
        {
            for (int g = 0; g < GroupCount; g++) perGroup[g] = perVertex[Rep[g]];
        }

        /// <summary>Per group → every region vertex of the group.</summary>
        public void Scatter(Vector3[] perGroup, Vector3[] perVertex)
        {
            for (int i = 0; i < Count; i++) perVertex[i] = perGroup[Group[i]];
        }

        /// <summary>Area-weighted face normals per group (Unity's front face: Cross(b − a, c − a)).</summary>
        public void RecomputeNormals(Vector3[] groupPos, Vector3[] outNormals)
        {
            for (int g = 0; g < GroupCount; g++) outNormals[g] = Vector3.zero;
            var tr = Triangles;
            for (int i = 0; i + 2 < tr.Length; i += 3)
            {
                int a = tr[i], b = tr[i + 1], c = tr[i + 2];
                var n = Vector3.Cross(groupPos[b] - groupPos[a], groupPos[c] - groupPos[a]);
                outNormals[a] += n; outNormals[b] += n; outNormals[c] += n;
            }
            for (int g = 0; g < GroupCount; g++)
            {
                var n = outNormals[g];
                float len = n.magnitude;
                outNormals[g] = len > 1e-20f ? n / len : Vector3.up;
            }
        }

        private int[] _queue = new int[0];

        /// <summary>Breadth-first hop count from the seed groups (int.MaxValue where not reached within maxHops).</summary>
        public void HopDistance(bool[] seeds, int maxHops, int[] outHops)
        {
            if (_queue.Length < GroupCount) _queue = new int[GroupCount];
            int head = 0, tail = 0;
            for (int g = 0; g < GroupCount; g++)
            {
                if (seeds[g]) { outHops[g] = 0; _queue[tail++] = g; }
                else outHops[g] = int.MaxValue;
            }
            while (head < tail)
            {
                int g = _queue[head++];
                int h = outHops[g];
                if (h >= maxHops) continue;
                foreach (int n in Neighbors[g])
                {
                    if (outHops[n] != int.MaxValue) continue;
                    outHops[n] = h + 1;
                    _queue[tail++] = n;
                }
            }
        }
    }
}
