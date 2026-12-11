using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Clothing
{
    /// <summary>The skin seen from the fabric's side: per skin point, the garment triangle right above it (along the skin
    /// normal) at rest, where in it (barycentric) and how high. Each frame the fabric is lifted where the skin would come
    /// through between the garment's vertices (a garment's triangles are much larger than the body's), keeping each skin
    /// point under its triangle by its rest height, at most the gap.</summary>
    public sealed class GarmentCover
    {
        /// <summary>Fabric this far inside the skin at rest still counts as over it (world units: 5 mm).</summary>
        public const float Behind = 0.05f;
        private const int Passes = 4;

        private readonly int[] _tri;      // per skin point: first index into the triangle list, -1 = none
        private readonly float[] _b;      // per skin point: 3 barycentric weights
        private readonly float[] _height; // per skin point
        private readonly int[] _tris;
        private Vector3[] _work = new Vector3[0];
        private Vector3[] _step = new Vector3[0];

        public bool Has(int s) => _tri[s] >= 0;
        public float Height(int s) => _height[s];

        private GarmentCover(int skinCount, int[] tris)
        {
            _tri = new int[skinCount];
            _b = new float[skinCount * 3];
            _height = new float[skinCount];
            _tris = tris;
            for (int i = 0; i < skinCount; i++) _tri[i] = -1;
        }

        /// <param name="fabricPos">Garment vertices at rest (world).</param>
        /// <param name="tris">Garment triangles as index triples into <paramref name="fabricPos"/>.</param>
        /// <param name="reach">Fabric farther above the skin than this does not cover it.</param>
        public static GarmentCover Build(Vector3[] fabricPos, int[] tris, Vector3[] skinPos, Vector3[] skinNrm, float reach)
        {
            var c = new GarmentCover(skinPos.Length, tris);
            float cell = Mathf.Max(reach * 0.5f, 0.05f);
            var grid = new Dictionary<long, List<int>>();
            long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
            int C(float v) => Mathf.FloorToInt(v / cell);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = fabricPos[tris[t]], b = fabricPos[tris[t + 1]], d = fabricPos[tris[t + 2]];
                var mn = Vector3.Min(a, Vector3.Min(b, d)); var mx = Vector3.Max(a, Vector3.Max(b, d));
                for (int x = C(mn.x); x <= C(mx.x); x++)
                    for (int y = C(mn.y); y <= C(mx.y); y++)
                        for (int z = C(mn.z); z <= C(mx.z); z++)
                        {
                            long k = Key(x, y, z);
                            if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                            l.Add(t);
                        }
            }
            var seen = new HashSet<int>();
            for (int s = 0; s < skinPos.Length; s++)
            {
                var o = skinPos[s]; var n = skinNrm[s];
                if (n == Vector3.zero) continue;
                var p0 = o - n * Behind; var p1 = o + n * reach;
                var mn = Vector3.Min(p0, p1); var mx = Vector3.Max(p0, p1);
                seen.Clear();
                float best = float.MaxValue; int bestT = -1; float bu = 0f, bv = 0f;
                for (int x = C(mn.x); x <= C(mx.x); x++)
                    for (int y = C(mn.y); y <= C(mx.y); y++)
                        for (int z = C(mn.z); z <= C(mx.z); z++)
                        {
                            if (!grid.TryGetValue(Key(x, y, z), out var l)) continue;
                            foreach (int t in l)
                            {
                                if (!seen.Add(t)) continue;
                                if (!Ray(o, n, fabricPos[tris[t]], fabricPos[tris[t + 1]], fabricPos[tris[t + 2]], out float h, out float u, out float v)) continue;
                                if (h < -Behind || h > reach) continue;
                                // The innermost layer of this garment over the skin; above beats a hit behind.
                                float rank = h >= 0f ? h : reach - h;
                                if (rank < best) { best = rank; bestT = t; bu = u; bv = v; c._height[s] = h; }
                            }
                        }
                if (bestT < 0) continue;
                c._tri[s] = bestT;
                c._b[s * 3] = 1f - bu - bv; c._b[s * 3 + 1] = bu; c._b[s * 3 + 2] = bv;
            }
            return c;
        }

        /// <summary>Lifts the fabric (adds to <paramref name="delta"/>, per fabric vertex) where a skin point would be less
        /// than its least height (rest height, at most <paramref name="gap"/>) under its triangle.</summary>
        /// <returns>Skin points that needed it; <paramref name="deepest"/> = the largest lift asked for.</returns>
        public int Lift(Vector3[] fabricNow, Vector3[] skinNow, Vector3[] skinNrm, float gap, Vector3[] delta, out float deepest)
            => Lift(fabricNow, skinNow, skinNrm, gap, delta, out deepest, null);

        /// <summary>Per skin point under the garment: how high the game draws the fabric (<paramref name="fabricRestNow"/>)
        /// above the undented skin (<paramref name="skinRestNow"/>) in the pose now (else its height at the build). Take it
        /// with the breasts unmoved by us; pass it to <see cref="Lift"/>.</summary>
        public void RestHeights(Vector3[] fabricRestNow, Vector3[] skinRestNow, Vector3[] skinNrm, float[] into)
        {
            for (int s = 0; s < _tri.Length; s++)
            {
                int t = _tri[s];
                if (t < 0) { into[s] = 0f; continue; }
                var n = skinNrm[s];
                if (n == Vector3.zero) { into[s] = _height[s]; continue; }
                float wa = _b[s * 3], wb = _b[s * 3 + 1], wd = _b[s * 3 + 2];
                var ra = fabricRestNow[_tris[t]]; var rb = fabricRestNow[_tris[t + 1]]; var rd = fabricRestNow[_tris[t + 2]]; var rs = skinRestNow[s];
                into[s] = (ra.x * wa + rb.x * wb + rd.x * wd - rs.x) * n.x + (ra.y * wa + rb.y * wb + rd.y * wd - rs.y) * n.y
                        + (ra.z * wa + rb.z * wb + rd.z * wd - rs.z) * n.z;
            }
        }

        /// <summary>As above, with each skin point's rest height from <paramref name="restHeights"/> (see
        /// <see cref="RestHeights"/>) instead of its height at the build; null: the height at the build.</summary>
        public int Lift(Vector3[] fabricNow, Vector3[] skinNow, Vector3[] skinNrm, float gap, Vector3[] delta, out float deepest,
            float[]? restHeights)
        {
            int nf = fabricNow.Length;
            if (_work.Length != nf) { _work = new Vector3[nf]; _step = new Vector3[nf]; }
            for (int i = 0; i < nf; i++) _work[i] = fabricNow[i] + delta[i];
            deepest = 0f;
            int first = 0;
            for (int pass = 0; pass < Passes; pass++)
            {
                System.Array.Clear(_step, 0, nf);
                int count = 0;
                for (int s = 0; s < _tri.Length; s++)
                {
                    int t = _tri[s];
                    if (t < 0) continue;
                    int a = _tris[t], b = _tris[t + 1], d = _tris[t + 2];
                    float wa = _b[s * 3], wb = _b[s * 3 + 1], wd = _b[s * 3 + 2];
                    var n = skinNrm[s];
                    var A = _work[a]; var B = _work[b]; var D = _work[d]; var S = skinNow[s];
                    float fx = A.x * wa + B.x * wb + D.x * wd, fy = A.y * wa + B.y * wb + D.y * wd, fz = A.z * wa + B.z * wb + D.z * wd;
                    float rest = restHeights != null ? restHeights[s] : _height[s];
                    float least = rest < gap ? rest : gap;
                    float h = (fx - S.x) * n.x + (fy - S.y) * n.y + (fz - S.z) * n.z;
                    if (h >= least - 1e-5f) continue;
                    float lift = least - h;
                    count++;
                    if (pass == 0 && lift > deepest) deepest = lift;
                    // Smallest change of the three corners that lifts the point by `lift`: each moves by its weight / Σw².
                    float sum2 = wa * wa + wb * wb + wd * wd;
                    if (sum2 < 1e-8f) continue;
                    float k = lift / sum2;
                    Up(a, n * (k * wa)); Up(b, n * (k * wb)); Up(d, n * (k * wd));
                }
                if (pass == 0) first = count;
                if (count == 0) break;
                for (int i = 0; i < nf; i++) { _work[i] += _step[i]; delta[i] += _step[i]; }
            }
            return first;
        }

        /// <summary>Several skin points lift one corner: it takes the largest of their lifts along each direction.</summary>
        private void Up(int i, Vector3 v)
        {
            if (v.sqrMagnitude > _step[i].sqrMagnitude) _step[i] = v;
        }

        private static bool Ray(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t, out float u, out float v)
        {
            t = u = v = 0f;
            var e1 = b - a; var e2 = c - a; var pv = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, pv);
            if (det > -1e-12f && det < 1e-12f) return false;
            float inv = 1f / det; var tv = o - a;
            u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) return false;
            var qv = Vector3.Cross(tv, e1);
            v = Vector3.Dot(d, qv) * inv; if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, qv) * inv;
            return true;
        }
    }
}
