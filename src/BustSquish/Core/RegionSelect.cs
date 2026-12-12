using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>The breast region of a mesh: bust-weighted vertices plus a one-ring halo that never moves.</summary>
    public sealed class RegionResult
    {
        /// <summary>Mesh vertex indices: bust vertices first, then the halo.</summary>
        public int[] Vertices = new int[0];
        /// <summary>Per region vertex: how far it may move, smoothstep(0.05, 0.35, bust weight), or with a band by its
        /// distance across the skin from the breast (see <see cref="RegionSelect.Select"/>); halo = 0.</summary>
        public float[] Mask = new float[0];
        /// <summary>Per region vertex: 0 = left breast, 1 = right breast.</summary>
        public byte[] Side = new byte[0];
        /// <summary>Per region vertex: summed weight on the cf_J_Mune* bones, i.e. how much it follows the breast; halo = 0.</summary>
        public float[] BustWeight = new float[0];
        /// <summary>Vertices [0, CoreCount) belong to this region and may move; the rest are the fixed halo, which
        /// this region never writes (a halo vertex may belong to another area).</summary>
        public int CoreCount;
    }

    public static class RegionSelect
    {
        public const float MinBustWeight = 0.05f;
        public const float FullBustWeight = 0.35f;

        /// <param name="boneIdx">4 bone indices per vertex.</param>
        /// <param name="boneW">4 weights per vertex.</param>
        /// <param name="isBust">Per bone: a cf_J_Mune* bone.</param>
        /// <param name="isLeft">Per bone: on the left side (_L).</param>
        /// <param name="positions">Mesh vertex positions, for the band (null: no band).</param>
        /// <param name="band">How far across the skin (in <paramref name="positions"/> units) the region reaches past the
        /// breast tissue (bust weight ≥ <see cref="FullBustWeight"/>): free up to a quarter of it, fading to 0 at it. The
        /// skin around the breast (flank, rear base, under it) dents under an arm and stretches when the breast moves,
        /// instead of ending where the breast's bone weights end. 0: no band.</param>
        public static RegionResult Select(int vertexCount, int[] boneIdx, float[] boneW, bool[] isBust, bool[] isLeft, int[] triangles,
            Vector3[]? positions = null, float band = 0f)
            => SelectCore(vertexCount, boneIdx, boneW, isBust, isLeft, null, triangles, positions, band, null, MinBustWeight, FullBustWeight);

        /// <summary>Another body area (butt, thighs): like <see cref="Select"/> with <paramref name="isSeed"/> bones in
        /// place of the bust bones, but vertices weighted ≥ <see cref="FullBustWeight"/> to <paramref name="isStop"/> bones
        /// (where the area ends: the knee for a thigh) and <paramref name="claimed"/> ones (owned by an area selected
        /// before) are never core; core vertices next to either cannot move, the ring after them half. Seed weight from
        /// <paramref name="minWeight"/> counts, from <paramref name="fullWeight"/> it moves freely (a butt cheek's own bone
        /// carries little weight).</summary>
        public static RegionResult SelectArea(int vertexCount, int[] boneIdx, float[] boneW, bool[] isSeed, bool[] isLeft, bool[] isStop,
            int[] triangles, Vector3[] positions, float band, bool[] claimed, float minWeight = MinBustWeight, float fullWeight = FullBustWeight)
            => SelectCore(vertexCount, boneIdx, boneW, isSeed, isLeft, isStop, triangles, positions, band, claimed, minWeight, fullWeight);

        private static RegionResult SelectCore(int vertexCount, int[] boneIdx, float[] boneW, bool[] isBust, bool[] isLeft, bool[]? isStop,
            int[] triangles, Vector3[]? positions, float band, bool[]? claimed, float minW, float fullW)
        {
            var bust = new float[vertexCount];
            var left = new float[vertexCount];
            var right = new float[vertexCount];
            for (int v = 0; v < vertexCount; v++)
            {
                for (int k = 0; k < 4; k++)
                {
                    int b = boneIdx[v * 4 + k];
                    float w = boneW[v * 4 + k];
                    if (w <= 0f || b < 0 || b >= isBust.Length || !isBust[b]) continue;
                    bust[v] += w;
                    if (isLeft[b]) left[v] += w; else right[v] += w;
                }
            }

            bool[]? blocked = null;
            if (isStop != null || claimed != null)
            {
                blocked = new bool[vertexCount];
                for (int v = 0; v < vertexCount; v++)
                {
                    if (claimed != null && claimed[v]) { blocked[v] = true; continue; }
                    if (isStop == null) continue;
                    float st = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        int b = boneIdx[v * 4 + k];
                        if (b >= 0 && b < isStop.Length && isStop[b]) st += boneW[v * 4 + k];
                    }
                    blocked[v] = st >= FullBustWeight;
                }
            }

            float[]? dist = null; byte[]? nearSide = null;
            bool banded = positions != null && band > 0f;
            float[]? dL = null, dR = null;
            if (banded)
            {
                dL = Distances(positions!, triangles, bust, right, left, 0, fullW);
                dR = Distances(positions!, triangles, bust, right, left, 1, fullW);
                dist = new float[vertexCount]; nearSide = new byte[vertexCount];
                for (int v = 0; v < vertexCount; v++) { dist[v] = Mathf.Min(dL[v], dR[v]); nearSide[v] = dR[v] < dL[v] ? (byte)1 : (byte)0; }
            }

            var inRegion = new bool[vertexCount];
            var verts = new List<int>();
            for (int v = 0; v < vertexCount; v++)
                if ((blocked == null || !blocked[v]) && (bust[v] >= minW || (banded && dist![v] <= band))) { inRegion[v] = true; verts.Add(v); }
            int bustCount = verts.Count;
            var regionSide = new byte[vertexCount];
            foreach (int v in verts)
                regionSide[v] = bust[v] >= minW || !banded ? (right[v] > left[v] ? (byte)1 : (byte)0) : nearSide![v];

            // Halo: every vertex sharing a triangle with a region vertex.
            var haloSide = new Dictionary<int, byte>();
            var isCore = (bool[])inRegion.Clone();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                int seed = isCore[a] ? a : isCore[b] ? b : isCore[c] ? c : -1;
                if (seed < 0) continue;
                byte side = regionSide[seed];
                foreach (int v in new[] { a, b, c })
                {
                    if (inRegion[v]) continue;
                    inRegion[v] = true;
                    verts.Add(v);
                    haloSide[v] = side;
                }
            }

            var result = new RegionResult
            {
                Vertices = verts.ToArray(),
                Mask = new float[verts.Count],
                Side = new byte[verts.Count],
                BustWeight = new float[verts.Count],
            };
            result.CoreCount = bustCount;
            float[]? edge = blocked != null ? EdgeFade(vertexCount, triangles, positions, inRegion, bustCount, verts, blocked) : null;
            for (int i = 0; i < verts.Count; i++)
            {
                int v = verts[i];
                if (i < bustCount)
                {
                    result.Mask[i] = SmoothStep(minW, fullW, bust[v]);
                    if (banded) result.Mask[i] = Mathf.Max(result.Mask[i], 1f - SmoothStep(0.25f * band, band, dist![v]));
                    if (edge != null) result.Mask[i] *= edge[v];
                    result.BustWeight[i] = bust[v];
                    result.Side[i] = regionSide[v];
                }
                else
                {
                    result.Side[i] = haloSide[v];
                }
            }
            return result;
        }

        /// <summary>Per vertex: 0 for core vertices sharing a triangle (or a position, across a seam) with a blocked one,
        /// 0.5 for those one ring further, else 1.</summary>
        private static float[] EdgeFade(int n, int[] tris, Vector3[]? pos, bool[] inRegion, int coreCount, List<int> verts, bool[] blocked)
        {
            var core = new bool[n];
            for (int i = 0; i < coreCount; i++) core[verts[i]] = true;
            int[] weld = new int[n];
            if (pos != null)
            {
                var byPos = new Dictionary<(float, float, float), int>();
                for (int v = 0; v < n; v++)
                {
                    var k = (pos[v].x, pos[v].y, pos[v].z);
                    if (!byPos.TryGetValue(k, out int id)) { id = v; byPos[k] = id; }
                    weld[v] = id;
                }
            }
            else for (int v = 0; v < n; v++) weld[v] = v;
            // A welded position is blocked when any of its vertices is.
            var wBlocked = new bool[n];
            for (int v = 0; v < n; v++) if (blocked[v]) wBlocked[weld[v]] = true;
            var ring1 = new bool[n];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = weld[tris[t]], b = weld[tris[t + 1]], c = weld[tris[t + 2]];
                if (wBlocked[a] || wBlocked[b] || wBlocked[c]) { ring1[a] = ring1[b] = ring1[c] = true; }
            }
            var ring2 = new bool[n];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = weld[tris[t]], b = weld[tris[t + 1]], c = weld[tris[t + 2]];
                if (ring1[a] || ring1[b] || ring1[c]) { ring2[a] = ring2[b] = ring2[c] = true; }
            }
            var f = new float[n];
            for (int v = 0; v < n; v++)
            {
                int w = weld[v];
                f[v] = !core[v] ? 0f : ring1[w] ? 0f : ring2[w] ? 0.5f : 1f;
            }
            return f;
        }

        /// <summary>Per vertex: distance across the skin to the breast tissue (bust weight ≥ FullBustWeight) of
        /// <paramref name="which"/> breast (0 left, 1 right), along mesh edges, vertices at the same position (seams)
        /// joined; infinity where none is reached.</summary>
        private static float[] Distances(Vector3[] pos, int[] tris, float[] bust, float[] right, float[] left, int which, float fullW)
        {
            int n = pos.Length;
            var weld = new int[n];
            var byPos = new Dictionary<(float, float, float), int>();
            for (int v = 0; v < n; v++)
            {
                var k = (pos[v].x, pos[v].y, pos[v].z);
                if (!byPos.TryGetValue(k, out int id)) { id = byPos.Count; byPos[k] = id; }
                weld[v] = id;
            }
            int m = byPos.Count;
            var at = new Vector3[m];
            for (int v = 0; v < n; v++) at[weld[v]] = pos[v];
            var nb = new List<int>[m];
            for (int i = 0; i < m; i++) nb[i] = new List<int>(6);
            for (int t = 0; t + 2 < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = weld[tris[t + e]], b = weld[tris[t + (e + 1) % 3]];
                    if (a == b || nb[a].Contains(b)) continue;
                    nb[a].Add(b); nb[b].Add(a);
                }
            var d = new float[m];
            for (int i = 0; i < m; i++) d[i] = float.PositiveInfinity;
            var heap = new MinHeap();
            for (int v = 0; v < n; v++)
                if (bust[v] >= fullW && (right[v] > left[v] ? 1 : 0) == which && d[weld[v]] > 0f) { d[weld[v]] = 0f; heap.Push(0f, weld[v]); }
            while (heap.Count > 0)
            {
                heap.Pop(out float dg, out int g);
                if (dg > d[g]) continue;
                foreach (int o in nb[g])
                {
                    float nd = dg + (at[g] - at[o]).magnitude;
                    if (nd < d[o]) { d[o] = nd; heap.Push(nd, o); }
                }
            }
            var dist = new float[n];
            for (int v = 0; v < n; v++) dist[v] = d[weld[v]];
            return dist;
        }

        private sealed class MinHeap
        {
            private readonly List<(float k, int v)> _a = new List<(float, int)>();
            public int Count => _a.Count;
            public void Push(float k, int v)
            {
                _a.Add((k, v));
                int i = _a.Count - 1;
                while (i > 0) { int p = (i - 1) / 2; if (_a[p].k <= k) break; _a[i] = _a[p]; i = p; }
                _a[i] = (k, v);
            }
            public void Pop(out float k, out int v)
            {
                (k, v) = _a[0];
                var last = _a[_a.Count - 1];
                _a.RemoveAt(_a.Count - 1);
                if (_a.Count == 0) return;
                int i = 0;
                while (true)
                {
                    int c = 2 * i + 1;
                    if (c >= _a.Count) break;
                    if (c + 1 < _a.Count && _a[c + 1].k < _a[c].k) c++;
                    if (_a[c].k >= last.k) break;
                    _a[i] = _a[c]; i = c;
                }
                _a[i] = last;
            }
        }

        public static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = (x - edge0) / (edge1 - edge0);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }
    }
}
