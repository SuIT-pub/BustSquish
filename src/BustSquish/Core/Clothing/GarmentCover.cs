using System.Collections.Generic;
using BustSquish.Core;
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
        private readonly float[] _side;   // per skin point: +1/-1, which way the triangle's normal points away from the skin
        private readonly int[] _tris;
        private Vector3[] _work = new Vector3[0];
        private Vector3[] _step = new Vector3[0];
        // Per triangle, per pass of Lift: its unit normal (0, 0, 0: none), computed once for all skin points on it.
        private float[] _tn = new float[0];
        private int[] _tnPass = new int[0];
        private int _passStamp;

        public bool Has(int s) => _tri[s] >= 0;
        public float Height(int s) => _height[s];
        /// <summary>Whether this garment lies over skin point <paramref name="s"/>, at most <paramref name="reach"/> above it.</summary>
        public bool Covers(int s, float reach) => _tri[s] >= 0 && _height[s] <= reach && _height[s] >= -Behind;
        /// <summary>Dev: skin point s's triangle (first index into <see cref="Tris"/>, -1 none) and its point on it.</summary>
        public int Tri(int s) => _tri[s];
        public int[] Tris => _tris;
        public Vector3 PointOn(int s, Vector3[] fabric) { int t = _tri[s]; return fabric[_tris[t]] * _b[s * 3] + fabric[_tris[t + 1]] * _b[s * 3 + 1] + fabric[_tris[t + 2]] * _b[s * 3 + 2]; }

        private GarmentCover(int skinCount, int[] tris)
        {
            _tri = new int[skinCount];
            _b = new float[skinCount * 3];
            _height = new float[skinCount];
            _side = new float[skinCount];
            _tris = tris;
            for (int i = 0; i < skinCount; i++) _tri[i] = -1;
        }

        /// <param name="fabricPos">Garment vertices at rest (world).</param>
        /// <param name="tris">Garment triangles as index triples into <paramref name="fabricPos"/>.</param>
        /// <param name="reach">Fabric farther above the skin than this does not cover it.</param>
        /// <param name="cell">Search grid cell (world units); 0: 15 % of the reach (6 mm), at least 5 mm.</param>
        private static readonly Vector3 Pad = new Vector3(1e-5f, 1e-5f, 1e-5f);

        public static GarmentCover Build(Vector3[] fabricPos, int[] tris, Vector3[] skinPos, Vector3[] skinNrm, float reach, float cell = 0f)
        {
            var c = new GarmentCover(skinPos.Length, tris);
            if (cell <= 0f) cell = Mathf.Max(reach * 0.15f, 0.05f);
            var grid = new Dictionary<long, List<int>>(LongKey.Instance);
            long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
            int C(float v) => Mathf.FloorToInt(v / cell);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = fabricPos[tris[t]], b = fabricPos[tris[t + 1]], d = fabricPos[tris[t + 2]];
                // A hair wider: a ray through a cell's corner finds a triangle that only touches that corner.
                var mn = Vector3.Min(a, Vector3.Min(b, d)) - Pad; var mx = Vector3.Max(a, Vector3.Max(b, d)) + Pad;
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
                // Walk the cells the ray crosses (behind the skin to the reach above it), in order; stop once a cell lies
                // beyond the nearest fabric found above the skin.
                var p0 = o - n * Behind;
                float len = Behind + reach;
                seen.Clear();
                float best = float.MaxValue; int bestT = -1; float bu = 0f, bv = 0f;
                int x = C(p0.x), y = C(p0.y), z = C(p0.z);
                int sx = n.x > 0f ? 1 : n.x < 0f ? -1 : 0, sy = n.y > 0f ? 1 : n.y < 0f ? -1 : 0, sz = n.z > 0f ? 1 : n.z < 0f ? -1 : 0;
                float Next(float p, int c, int st, float dir) => st == 0 ? float.MaxValue : (((c + (st > 0 ? 1 : 0)) * cell) - p) / dir;
                float tx = Next(p0.x, x, sx, n.x), ty = Next(p0.y, y, sy, n.y), tz = Next(p0.z, z, sz, n.z);
                float dtx = sx == 0 ? float.MaxValue : cell / Mathf.Abs(n.x), dty = sy == 0 ? float.MaxValue : cell / Mathf.Abs(n.y), dtz = sz == 0 ? float.MaxValue : cell / Mathf.Abs(n.z);
                float enter = 0f;
                while (true)
                {
                    if (enter - Behind > best) break; // a front hit nearer than anything in this cell or later
                    if (grid.TryGetValue(Key(x, y, z), out var l))
                        foreach (int t in l)
                        {
                            if (!seen.Add(t)) continue;
                            if (!Ray(o, n, fabricPos[tris[t]], fabricPos[tris[t + 1]], fabricPos[tris[t + 2]], out float h, out float u, out float v)) continue;
                            if (h < -Behind || h > reach) continue;
                            // The innermost layer of this garment over the skin; above beats a hit behind.
                            float rank = h >= 0f ? h : reach - h;
                            // Equally high (an edge two triangles share): the lower triangle, whatever the search order.
                            if (rank < best || (rank == best && t < bestT)) { best = rank; bestT = t; bu = u; bv = v; c._height[s] = h; }
                        }
                    // Into the next cell along the ray.
                    if (tx <= ty && tx <= tz) { enter = tx; x += sx; tx += dtx; }
                    else if (ty <= tz) { enter = ty; y += sy; ty += dty; }
                    else { enter = tz; z += sz; tz += dtz; }
                    if (enter > len) break;
                }
                if (bestT < 0) continue;
                c._tri[s] = bestT;
                c._b[s * 3] = 1f - bu - bv; c._b[s * 3 + 1] = bu; c._b[s * 3 + 2] = bv;
                // Heights are taken across the fabric (its triangle's normal), not along the skin normal: where that
                // runs along the fabric (the side of a nipple) a point coming through still lay far "under" it.
                var q = fabricPos[tris[bestT]] * c._b[s * 3] + fabricPos[tris[bestT + 1]] * bu + fabricPos[tris[bestT + 2]] * bv;
                var tn = Normal(fabricPos[tris[bestT]], fabricPos[tris[bestT + 1]], fabricPos[tris[bestT + 2]]);
                if (tn == Vector3.zero) { c._side[s] = 0f; continue; }
                float across = Vector3.Dot(q - o, tn);
                c._side[s] = Mathf.Abs(across) > 1e-6f ? Mathf.Sign(across) : Mathf.Sign(Vector3.Dot(tn, n) + 1e-9f);
                c._height[s] = across * c._side[s];
            }
            return c;
        }

        // Per edge (vertex pair): the triangles on it (first index into the list), for the walk in Refit; built on first use.
        private Dictionary<long, int[]>? _edgeTris;

        private static long EdgeKey(int u, int v) => u < v ? ((long)u << 32) | (uint)v : ((long)v << 32) | (uint)u;

        /// <summary>Most triangles a skin point walks over to find the one it lies under now.</summary>
        private const int MaxWalk = 24;

        /// <summary>The pose changed since the build, or a bone we move slid the skin under the fabric: a skin point no
        /// longer under its triangle walks over the neighbouring triangles to the one it lies under now, and takes its
        /// place and height there (in <paramref name="restHeights"/> too, when given). Takes the undented skin and the
        /// fabric as the game draws it now.</summary>
        /// <returns>Skin points moved to another triangle.</returns>
        public int Refit(Vector3[] fabricRestNow, Vector3[] skinRestNow, Vector3[] skinNrm, float[]? restHeights)
        {
            int moved = 0;
            for (int s = 0; s < _tri.Length; s++)
            {
                int t = _tri[s];
                if (t < 0) continue;
                var p = skinRestNow[s];
                int walked = 0;
                Vector3 bc = Bary(p, fabricRestNow[_tris[t]], fabricRestNow[_tris[t + 1]], fabricRestNow[_tris[t + 2]]);
                const float Inside = -1e-3f;
                if (bc.x >= Inside && bc.y >= Inside && bc.z >= Inside) continue;
                float before = Mathf.Min(bc.x, Mathf.Min(bc.y, bc.z));
                _edgeTris ??= EdgeTriangles();
                while (walked < MaxWalk)
                {
                    // Across the edge opposite the most negative weight.
                    int k = bc.x <= bc.y && bc.x <= bc.z ? 0 : bc.y <= bc.z ? 1 : 2;
                    if (bc[k] >= Inside) break; // inside
                    int u = _tris[t + (k + 1) % 3], v = _tris[t + (k + 2) % 3];
                    int next = -1;
                    if (_edgeTris.TryGetValue(EdgeKey(u, v), out var on)) foreach (int o in on) if (o != t) { next = o; break; }
                    if (next < 0) break; // the garment's edge
                    t = next; walked++;
                    bc = Bary(p, fabricRestNow[_tris[t]], fabricRestNow[_tris[t + 1]], fabricRestNow[_tris[t + 2]]);
                }
                float after = Mathf.Min(bc.x, Mathf.Min(bc.y, bc.z));
                if (t == _tri[s] || after <= before || after < -OutsideSlack) continue; // nowhere better (the garment's edge)
                // Clamp onto the triangle (a point just past an edge: its nearest place on it).
                float bx = Mathf.Max(bc.x, 0f), by = Mathf.Max(bc.y, 0f), bz = Mathf.Max(bc.z, 0f), sum = bx + by + bz;
                if (sum <= 0f) continue;
                bx /= sum; by /= sum; bz /= sum;
                var A = fabricRestNow[_tris[t]]; var B = fabricRestNow[_tris[t + 1]]; var D = fabricRestNow[_tris[t + 2]];
                var tn = Normal(A, B, D);
                if (tn == Vector3.zero) continue;
                var q = A * bx + B * by + D * bz;
                float across = Vector3.Dot(q - p, tn);
                float side = Mathf.Abs(across) > 1e-6f ? Mathf.Sign(across) : Mathf.Sign(Vector3.Dot(tn, skinNrm[s]) + 1e-9f);
                _tri[s] = t;
                _b[s * 3] = bx; _b[s * 3 + 1] = by; _b[s * 3 + 2] = bz;
                _side[s] = side;
                _height[s] = across * side;
                if (restHeights != null) restHeights[s] = _height[s];
                moved++;
            }
            return moved;
        }

        private Dictionary<long, int[]> EdgeTriangles()
        {
            var l = new Dictionary<long, List<int>>(LongKey.Instance);
            for (int t = 0; t + 2 < _tris.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    long key = EdgeKey(_tris[t + k], _tris[t + (k + 1) % 3]);
                    if (!l.TryGetValue(key, out var x)) l[key] = x = new List<int>(2);
                    x.Add(t);
                }
            var d = new Dictionary<long, int[]>(l.Count, LongKey.Instance);
            foreach (var kv in l) d[kv.Key] = kv.Value.ToArray();
            return d;
        }

        /// <summary>Barycentric weights of <paramref name="p"/> projected onto the triangle's plane (a degenerate triangle: its middle).</summary>
        private static Vector3 Bary(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 v0 = b - a, v1 = c - a, v2 = p - a;
            float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1), d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1);
            float den = d00 * d11 - d01 * d01;
            if (den <= 1e-20f) return new Vector3(1f / 3f, 1f / 3f, 1f / 3f);
            float v = (d11 * d20 - d01 * d21) / den, w = (d00 * d21 - d01 * d20) / den;
            return new Vector3(1f - v - w, v, w);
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
                var ra = fabricRestNow[_tris[t]]; var rb = fabricRestNow[_tris[t + 1]]; var rd = fabricRestNow[_tris[t + 2]]; var rs = skinRestNow[s];
                n = Across(s, ra, rb, rd, n);
                if (n == Vector3.zero) { into[s] = _height[s]; continue; }
                float wa = _b[s * 3], wb = _b[s * 3 + 1], wd = _b[s * 3 + 2];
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
            int nt = _tris.Length / 3;
            // A skin point no longer under its triangle (the pose changed since the build, or a bone we move slid the skin
            // under the fabric) is not measured against it: its height there means nothing.
            if (_still.Length != _tri.Length) _still = new bool[_tri.Length];
            for (int s = 0; s < _tri.Length; s++)
            {
                int t = _tri[s];
                _still[s] = t >= 0 && Under(skinNow[s], _work[_tris[t]], _work[_tris[t + 1]], _work[_tris[t + 2]]);
            }
            if (_tnPass.Length != nt) { _tnPass = new int[nt]; _tn = new float[nt * 3]; _passStamp = 0; }
            const float zeroSq = 1E-05F * 1E-05F; // Vector3 == Vector3.zero
            for (int pass = 0; pass < Passes; pass++)
            {
                System.Array.Clear(_step, 0, nf);
                int stamp = ++_passStamp;
                if (stamp == int.MaxValue) { System.Array.Clear(_tnPass, 0, nt); _passStamp = stamp = 1; }
                int count = 0;
                for (int s = 0; s < _tri.Length; s++)
                {
                    int t = _tri[s];
                    if (t < 0 || !_still[s]) continue;
                    int a = _tris[t], b = _tris[t + 1], d = _tris[t + 2];
                    float wa = _b[s * 3], wb = _b[s * 3 + 1], wd = _b[s * 3 + 2];
                    var A = _work[a]; var B = _work[b]; var D = _work[d]; var S = skinNow[s];
                    // Across(s, A, B, D, skinNrm[s]) in scalars, the triangle's normal taken once per pass.
                    float nx, ny, nz, side = _side[s];
                    bool tri = false;
                    if (side != 0f)
                    {
                        int ti = t / 3, o = ti * 3;
                        if (_tnPass[ti] != stamp)
                        {
                            _tnPass[ti] = stamp;
                            float ex = B.x - A.x, ey = B.y - A.y, ez = B.z - A.z, gx = D.x - A.x, gy = D.y - A.y, gz = D.z - A.z;
                            float cx = ey * gz - ez * gy, cy = ez * gx - ex * gz, cz = ex * gy - ey * gx;
                            float sq = cx * cx + cy * cy + cz * cz;
                            float m = (float)System.Math.Sqrt(sq);
                            if (m > 1e-12f) { _tn[o] = cx / m; _tn[o + 1] = cy / m; _tn[o + 2] = cz / m; }
                            else { _tn[o] = 0f; _tn[o + 1] = 0f; _tn[o + 2] = 0f; }
                        }
                        nx = _tn[o]; ny = _tn[o + 1]; nz = _tn[o + 2];
                        tri = nx != 0f || ny != 0f || nz != 0f;
                        if (tri) { nx *= side; ny *= side; nz *= side; }
                        // Turned over since the build (a bone moved under fabric bridging a crease): away from the skin is
                        // along the skin's normal then, never into it.
                        var sn0 = skinNrm[s];
                        if (tri && nx * sn0.x + ny * sn0.y + nz * sn0.z < 0f) tri = false;
                    }
                    else nx = ny = nz = 0f;
                    if (!tri)
                    {
                        var sn = skinNrm[s];
                        nx = sn.x; ny = sn.y; nz = sn.z;
                        if (nx * nx + ny * ny + nz * nz < zeroSq) continue;
                    }
                    float fx = A.x * wa + B.x * wb + D.x * wd, fy = A.y * wa + B.y * wb + D.y * wd, fz = A.z * wa + B.z * wb + D.z * wd;
                    float rest = restHeights != null ? restHeights[s] : _height[s];
                    float least = rest < gap ? rest : gap;
                    float h = (fx - S.x) * nx + (fy - S.y) * ny + (fz - S.z) * nz;
                    if (h >= least - 1e-5f) continue;
                    float lift = least - h;
                    count++;
                    if (pass == 0 && lift > deepest) deepest = lift;
                    // Smallest change of the three corners that lifts the point by `lift`: each moves by its weight / Σw².
                    float sum2 = wa * wa + wb * wb + wd * wd;
                    if (sum2 < 1e-8f) continue;
                    float k = lift / sum2;
                    Up(a, nx, ny, nz, k * wa); Up(b, nx, ny, nz, k * wb); Up(d, nx, ny, nz, k * wd);
                }
                if (pass == 0) first = count;
                if (count == 0) break;
                for (int i = 0; i < nf; i++) { _work[i] += _step[i]; delta[i] += _step[i]; }
            }
            return first;
        }

        /// <summary>Skin point s's direction away from the skin across its triangle (a, b, d); the skin normal where the
        /// triangle has no normal or the point no side.</summary>
        private Vector3 Across(int s, Vector3 a, Vector3 b, Vector3 d, Vector3 skinNrm)
        {
            float side = _side[s];
            if (side == 0f) return skinNrm;
            var tn = Normal(a, b, d);
            if (tn == Vector3.zero) return skinNrm;
            tn *= side;
            return Vector3.Dot(tn, skinNrm) < 0f ? skinNrm : tn; // turned over: away from the skin, never into it
        }

        private static Vector3 Normal(Vector3 a, Vector3 b, Vector3 d)
        {
            var c = Vector3.Cross(b - a, d - a);
            float m = c.magnitude;
            return m > 1e-12f ? c / m : Vector3.zero;
        }

        private bool[] _still = new bool[0];

        /// <summary>How far outside its triangle (in barycentric units, a triangle's size) a skin point may lie and still be
        /// taken as under it: a neighbouring triangle's edge, not several triangles away.</summary>
        public const float OutsideSlack = 0.5f;

        /// <summary>Whether <paramref name="p"/>, projected onto the triangle's plane, lies within it (up to <see cref="OutsideSlack"/>).</summary>
        private static bool Under(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            float v0x = b.x - a.x, v0y = b.y - a.y, v0z = b.z - a.z, v1x = c.x - a.x, v1y = c.y - a.y, v1z = c.z - a.z;
            float v2x = p.x - a.x, v2y = p.y - a.y, v2z = p.z - a.z;
            float d00 = v0x * v0x + v0y * v0y + v0z * v0z, d01 = v0x * v1x + v0y * v1y + v0z * v1z, d11 = v1x * v1x + v1y * v1y + v1z * v1z;
            float d20 = v2x * v0x + v2y * v0y + v2z * v0z, d21 = v2x * v1x + v2y * v1y + v2z * v1z;
            float den = d00 * d11 - d01 * d01;
            if (den <= 1e-20f) return true; // degenerate: no telling, keep the old behaviour
            float v = (d11 * d20 - d01 * d21) / den, w = (d00 * d21 - d01 * d20) / den, u = 1f - v - w;
            return u >= -OutsideSlack && v >= -OutsideSlack && w >= -OutsideSlack;
        }

        /// <summary>Several skin points lift one corner: it takes the largest of their lifts along each direction.</summary>
        private void Up(int i, float nx, float ny, float nz, float f)
        {
            float vx = nx * f, vy = ny * f, vz = nz * f;
            var st = _step[i];
            if (vx * vx + vy * vy + vz * vz > st.x * st.x + st.y * st.y + st.z * st.z) _step[i] = new Vector3(vx, vy, vz);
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
