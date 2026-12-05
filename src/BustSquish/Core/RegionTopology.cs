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
        /// <summary>Neighbours in compressed rows: group g's neighbours are NbIdx[NbStart[g] .. NbStart[g + 1]).</summary>
        public int[] NbStart = new int[0], NbIdx = new int[0];
        /// <summary>Region vertices of each group, compressed rows.</summary>
        public int[] MemberStart = new int[0], MemberIdx = new int[0];
        /// <summary>Adjacent triangles (index of the triangle's first entry in <see cref="Triangles"/>), compressed rows.</summary>
        public int[] TriStart = new int[0], TriIdx = new int[0];

        public static RegionTopology Build(Vector3[] meshRestPositions, int[] meshTriangles, int[] regionVertices)
        {
            var t = new RegionTopology { Count = regionVertices.Length };
            var local = new Dictionary<int, int>(regionVertices.Length);
            for (int i = 0; i < regionVertices.Length; i++) local[regionVertices[i]] = i;

            var byKey = new Dictionary<WeldKey, int>();
            t.Group = new int[t.Count];
            var reps = new List<int>();
            for (int i = 0; i < t.Count; i++)
            {
                var p = meshRestPositions[regionVertices[i]];
                var k = new WeldKey(p);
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

            t.NbStart = new int[t.GroupCount + 1];
            for (int g = 0; g < t.GroupCount; g++) t.NbStart[g + 1] = t.NbStart[g] + t.Neighbors[g].Length;
            t.NbIdx = new int[t.NbStart[t.GroupCount]];
            for (int g = 0; g < t.GroupCount; g++) t.Neighbors[g].CopyTo(t.NbIdx, t.NbStart[g]);

            var triCount = new int[t.GroupCount + 1];
            foreach (int g in t.Triangles) triCount[g + 1]++;
            for (int g = 0; g < t.GroupCount; g++) triCount[g + 1] += triCount[g];
            t.TriStart = (int[])triCount.Clone();
            t.TriIdx = new int[t.Triangles.Length];
            var fill = new int[t.GroupCount];
            for (int k = 0; k < t.Triangles.Length; k++)
            {
                int g = t.Triangles[k];
                t.TriIdx[t.TriStart[g] + fill[g]++] = k - k % 3;
            }
            t._mark = new int[t.GroupCount];
            t._queue = new int[t.GroupCount];
            t.MemberStart = new int[t.GroupCount + 1];
            foreach (int g in t.Group) t.MemberStart[g + 1]++;
            for (int g = 0; g < t.GroupCount; g++) t.MemberStart[g + 1] += t.MemberStart[g];
            t.MemberIdx = new int[t.Count];
            var mfill = new int[t.GroupCount];
            for (int i = 0; i < t.Count; i++) { int g = t.Group[i]; t.MemberIdx[t.MemberStart[g] + mfill[g]++] = i; }
            t._affected = new int[t.GroupCount];
            return t;
        }

        /// <summary>Exact quantised position (a hash alone would weld distinct positions that collide).</summary>
        private readonly struct WeldKey : System.IEquatable<WeldKey>
        {
            private readonly long _x, _y, _z;

            public WeldKey(Vector3 p)
            {
                _x = (long)Mathf.Round(p.x / WeldQuantum); _y = (long)Mathf.Round(p.y / WeldQuantum); _z = (long)Mathf.Round(p.z / WeldQuantum);
            }

            public bool Equals(WeldKey o) => _x == o._x && _y == o._y && _z == o._z;
            public override bool Equals(object? obj) => obj is WeldKey o && Equals(o);
            public override int GetHashCode() => unchecked((int)((_x * 73856093L) ^ (_y * 19349663L) ^ (_z * 83492791L)));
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

        private int[] _mark = new int[0], _affected = new int[0];
        private int _stamp;

        /// <summary>Change of the area-weighted normal per group when the groups move by <paramref name="groupOffset"/>:
        /// normal(pos + offset) − normal(pos). Computed only around groups that moved; zero everywhere else.</summary>
        public void NormalDelta(Vector3[] groupPos, Vector3[] groupOffset, Vector3[] outDelta)
        {
            int gc = GroupCount;
            if (++_stamp == int.MaxValue) { System.Array.Clear(_mark, 0, _mark.Length); _stamp = 1; }
            int na = 0;
            for (int g = 0; g < gc; g++)
            {
                outDelta[g] = Vector3.zero;
                var o = groupOffset[g];
                if (o.x == 0f && o.y == 0f && o.z == 0f) continue;
                if (_mark[g] != _stamp) { _mark[g] = _stamp; _affected[na++] = g; }
                for (int k = NbStart[g]; k < NbStart[g + 1]; k++)
                {
                    int n = NbIdx[k];
                    if (_mark[n] != _stamp) { _mark[n] = _stamp; _affected[na++] = n; }
                }
            }
            var tr = Triangles;
            for (int q = 0; q < na; q++)
            {
                int g = _affected[q];
                float rx = 0, ry = 0, rz = 0, dx = 0, dy = 0, dz = 0;
                for (int k = TriStart[g]; k < TriStart[g + 1]; k++)
                {
                    int t0 = TriIdx[k];
                    int a = tr[t0], b = tr[t0 + 1], c = tr[t0 + 2];
                    Vector3 pa = groupPos[a], pb = groupPos[b], pc = groupPos[c];
                    Vector3 oa = groupOffset[a], ob = groupOffset[b], oc = groupOffset[c];
                    // rest
                    float ux = pb.x - pa.x, uy = pb.y - pa.y, uz = pb.z - pa.z;
                    float vx = pc.x - pa.x, vy = pc.y - pa.y, vz = pc.z - pa.z;
                    rx += uy * vz - uz * vy; ry += uz * vx - ux * vz; rz += ux * vy - uy * vx;
                    // deformed
                    ux += ob.x - oa.x; uy += ob.y - oa.y; uz += ob.z - oa.z;
                    vx += oc.x - oa.x; vy += oc.y - oa.y; vz += oc.z - oa.z;
                    dx += uy * vz - uz * vy; dy += uz * vx - ux * vz; dz += ux * vy - uy * vx;
                }
                float lr = Mathf.Sqrt(rx * rx + ry * ry + rz * rz), ld = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                if (lr < 1e-20f || ld < 1e-20f) continue;
                outDelta[g] = new Vector3(dx / ld - rx / lr, dy / ld - ry / lr, dz / ld - rz / lr);
            }
        }

        private int[] _queue = new int[0];

        /// <summary>Groups reached by the last <see cref="HopDistance"/>, in BFS order, or by increasing distance when
        /// distances were asked for (first <see cref="ReachedCount"/>).</summary>
        public int[] Reached => _queue;
        public int ReachedCount { get; private set; }

        /// <summary>Breadth-first hop count from the seed groups (int.MaxValue where not reached within maxHops).</summary>
        public void HopDistance(bool[] seeds, int maxHops, int[] outHops) => HopDistance(seeds, maxHops, outHops, null, 0f, null);

        /// <summary>As <see cref="HopDistance(bool[], int, int[])"/>, but with <paramref name="groupPos"/> given it also
        /// stops where the distance along the skin (the shortest path along the edges, written to
        /// <paramref name="outDist"/>) would pass <paramref name="maxDist"/>: a reach in the body, whatever the mesh
        /// resolution. Hops then count the edges along that shortest path.</summary>
        public void HopDistance(bool[] seeds, int maxHops, int[] outHops, Vector3[]? groupPos, float maxDist, float[]? outDist)
        {
            if (_queue.Length < GroupCount) _queue = new int[GroupCount];
            bool byDist = groupPos != null && outDist != null;
            if (byDist) { ShortestDistance(seeds, maxHops, outHops, groupPos!, maxDist, outDist!); return; }
            int head = 0, tail = 0;
            for (int g = 0; g < GroupCount; g++)
            {
                if (seeds[g]) { outHops[g] = 0; _queue[tail++] = g; }
                else outHops[g] = int.MaxValue;
            }
            var start = NbStart;
            var idx = NbIdx;
            var q = _queue;
            while (head < tail)
            {
                int g = q[head++];
                int h = outHops[g];
                if (h >= maxHops) continue;
                int end = start[g + 1];
                for (int k = start[g]; k < end; k++)
                {
                    int n = idx[k];
                    if (outHops[n] != int.MaxValue) continue;
                    outHops[n] = h + 1;
                    q[tail++] = n;
                }
            }
            ReachedCount = tail;
        }

        private float[] _heapD = new float[0];
        private int[] _heapG = new int[0];
        private int[] _settled = new int[0];
        private int _settleStamp;

        /// <summary>Dijkstra from the seeds over the edges (binary heap with stale entries), allocation-free after the
        /// first call.</summary>
        private void ShortestDistance(bool[] seeds, int maxHops, int[] outHops, Vector3[] groupPos, float maxDist, float[] outDist)
        {
            int cap = NbIdx.Length + GroupCount + 1;
            if (_heapD.Length < cap) { _heapD = new float[cap]; _heapG = new int[cap]; }
            if (_settled.Length < GroupCount) { _settled = new int[GroupCount]; _settleStamp = 0; }
            if (++_settleStamp == int.MaxValue) { System.Array.Clear(_settled, 0, _settled.Length); _settleStamp = 1; }
            int stamp = _settleStamp, size = 0, tail = 0;
            for (int g = 0; g < GroupCount; g++)
            {
                outHops[g] = int.MaxValue;
                outDist[g] = float.MaxValue;
                if (!seeds[g]) continue;
                outHops[g] = 0; outDist[g] = 0f;
                Push(0f, g, ref size);
            }
            var start = NbStart;
            var idx = NbIdx;
            while (size > 0)
            {
                float d = _heapD[0]; int g = _heapG[0];
                Pop(ref size);
                if (_settled[g] == stamp || d > outDist[g]) continue;
                _settled[g] = stamp;
                _queue[tail++] = g;
                int h = outHops[g];
                if (h >= maxHops) continue;
                var pg = groupPos[g];
                for (int k = start[g]; k < start[g + 1]; k++)
                {
                    int n = idx[k];
                    if (_settled[n] == stamp) continue;
                    var pn = groupPos[n];
                    float dx = pn.x - pg.x, dy = pn.y - pg.y, dz = pn.z - pg.z;
                    float nd = d + Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (nd > maxDist || nd >= outDist[n]) continue;
                    outDist[n] = nd;
                    outHops[n] = h + 1;
                    if (size < _heapD.Length) Push(nd, n, ref size);
                }
            }
            ReachedCount = tail;
            // Touched but never settled (heap full: cannot happen with the capacity above) counts as not reached.
            for (int g = 0; g < GroupCount; g++)
                if (_settled[g] != stamp && outHops[g] != int.MaxValue) { outHops[g] = int.MaxValue; outDist[g] = float.MaxValue; }
        }

        private void Push(float d, int g, ref int size)
        {
            int i = size++;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_heapD[parent] <= d) break;
                _heapD[i] = _heapD[parent]; _heapG[i] = _heapG[parent];
                i = parent;
            }
            _heapD[i] = d; _heapG[i] = g;
        }

        private void Pop(ref int size)
        {
            size--;
            if (size == 0) return;
            float d = _heapD[size]; int g = _heapG[size];
            int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= size) break;
                if (c + 1 < size && _heapD[c + 1] < _heapD[c]) c++;
                if (_heapD[c] >= d) break;
                _heapD[i] = _heapD[c]; _heapG[i] = _heapG[c];
                i = c;
            }
            _heapD[i] = d; _heapG[i] = g;
        }
    }
}
