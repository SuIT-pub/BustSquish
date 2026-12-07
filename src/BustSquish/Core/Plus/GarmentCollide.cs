using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Plus
{
    /// <summary>Fabric pushed by what presses it: fabric over a hand that lies on the skin goes under it; a bound garment
    /// vertex inside a collider otherwise goes to its surface, never
    /// closer to the skin under it than the garment's gap; the push carries its neighbours along over the garment's own
    /// edges, fading to nothing at the smoothing radius, so a pressed string dips smoothly instead of spiking.</summary>
    public sealed class GarmentCollide
    {
        private readonly int[] _nbStart, _nb;
        private readonly float[] _dist;
        private readonly List<int> _queue = new List<int>(), _touched = new List<int>();
        private readonly List<int> _hit = new List<int>();
        private float[] _box = new float[0]; // per shape: min x y z, max x y z

        /// <param name="count">Garment vertices (candidates).</param>
        /// <param name="edgesA">Edge ends (vertex indices), pairwise with <paramref name="edgesB"/>.</param>
        public GarmentCollide(int count, int[] edgesA, int[] edgesB)
        {
            var deg = new int[count + 1];
            for (int e = 0; e < edgesA.Length; e++) { deg[edgesA[e]]++; deg[edgesB[e]]++; }
            _nbStart = new int[count + 1];
            for (int i = 0; i < count; i++) _nbStart[i + 1] = _nbStart[i] + deg[i];
            _nb = new int[_nbStart[count]];
            var fill = new int[count];
            for (int e = 0; e < edgesA.Length; e++)
            {
                int a = edgesA[e], b = edgesB[e];
                _nb[_nbStart[a] + fill[a]++] = b;
                _nb[_nbStart[b] + fill[b]++] = a;
            }
            _dist = new float[count];
            for (int i = 0; i < count; i++) _dist[i] = float.MaxValue;
        }

        /// <param name="pos">Garment vertices as they lie now (after following the skin).</param>
        /// <param name="skinUnder">The (dented) skin point under each vertex.</param>
        /// <param name="skinNrm">The skin's outward normal there.</param>
        /// <param name="bound">Which vertices take part.</param>
        /// <param name="gap">Least height above the skin a pushed vertex keeps (world units).</param>
        /// <param name="outPush">Per vertex: how far it moves (zero when not pushed).</param>
        /// <returns>Vertices pushed directly by a collider.</returns>
        public int Collide(Vector3[] pos, Vector3[] skinUnder, Vector3[] skinNrm, bool[] bound, float gap,
            IReadOnlyList<Shape> shapes, float smoothRadius, Vector3[] outPush)
        {
            int n = pos.Length;
            System.Array.Clear(outPush, 0, n);
            _hit.Clear();
            int ns = shapes.Count;
            if (ns == 0) return 0;
            // Shape boxes once per call (Bounds is computed on every read), and their union for a quick reject.
            if (_box.Length < ns * 6) _box = new float[ns * 6];
            var all = Box3.Empty;
            for (int s = 0; s < ns; s++)
            {
                var b = shapes[s].Bounds;
                _box[s * 6] = b.Min.x; _box[s * 6 + 1] = b.Min.y; _box[s * 6 + 2] = b.Min.z;
                _box[s * 6 + 3] = b.Max.x; _box[s * 6 + 4] = b.Max.y; _box[s * 6 + 5] = b.Max.z;
                all.Encapsulate(b.Min); all.Encapsulate(b.Max);
            }
            var box = _box;
            for (int i = 0; i < n; i++)
            {
                if (!bound[i]) continue;
                var x = pos[i];
                // Quick reject on the column from the skin under the vertex up to it (a hand under the fabric counts).
                var cl = Vector3.Min(x, skinUnder[i]); var ch = Vector3.Max(x, skinUnder[i]);
                if (skinNrm[i] == Vector3.zero) { cl = ch = x; }
                if (ch.x < all.Min.x || ch.y < all.Min.y || ch.z < all.Min.z || cl.x > all.Max.x || cl.y > all.Max.y || cl.z > all.Max.z) continue;
                bool moved = false, underHand = false;
                // A hand between the skin and the fabric presses the fabric down: it goes under the hand (to the hand's
                // underside, at least the gap above the skin), never over it. Fabric already under it stays.
                var nn = skinNrm[i];
                if (nn != Vector3.zero)
                {
                    float h = Vector3.Dot(x - skinUnder[i], nn);
                    if (UnderHand(x, nn, h, gap, shapes, out float target))
                    {
                        underHand = true;
                        if (target < h) { x -= nn * (h - target); moved = true; }
                    }
                }
                if (!underHand)
                for (int pass = 0; pass < 2; pass++)
                {
                    bool now = false;
                    for (int s = 0; s < ns; s++)
                    {
                        int o = s * 6;
                        if (x.x < box[o] || x.y < box[o + 1] || x.z < box[o + 2] || x.x > box[o + 3] || x.y > box[o + 4] || x.z > box[o + 5]) continue;
                        if (!shapes[s].Push(x, 0f, out var t)) continue;
                        if ((t - x).sqrMagnitude > 1e-12f) { x = t; now = true; moved = true; }
                    }
                    if (!now) break;
                }
                if (!moved) continue;
                outPush[i] = Clamp(i, x - pos[i], pos, skinUnder, skinNrm, gap);
                _hit.Add(i);
            }
            if (_hit.Count == 0 || smoothRadius <= 0f) return _hit.Count;

            // Carry each direct push to the neighbours within the radius (distance along the garment's edges).
            foreach (int src in _hit)
            {
                var p0 = outPush[src];
                float l0 = p0.magnitude;
                if (l0 <= 0f) continue;
                _queue.Clear(); _touched.Clear();
                _queue.Add(src); _touched.Add(src); _dist[src] = 0f;
                for (int head = 0; head < _queue.Count; head++)
                {
                    int v = _queue[head];
                    for (int k = _nbStart[v]; k < _nbStart[v + 1]; k++)
                    {
                        int u = _nb[k];
                        if (!bound[u]) continue;
                        float d = _dist[v] + (pos[u] - pos[v]).magnitude;
                        if (d >= smoothRadius || d >= _dist[u]) continue;
                        if (_dist[u] == float.MaxValue) _touched.Add(u);
                        _dist[u] = d;
                        _queue.Add(u);
                    }
                }
                foreach (int u in _touched)
                {
                    if (u != src)
                    {
                        var carried = p0 * (1f - _dist[u] / smoothRadius);
                        if (carried.sqrMagnitude > outPush[u].sqrMagnitude) outPush[u] = Clamp(u, carried, pos, skinUnder, skinNrm, gap);
                    }
                    _dist[u] = float.MaxValue;
                }
            }
            return _hit.Count;
        }

        /// <summary>Steps (world units: 3 mm) along the column from the skin up to a vertex when looking for a hand in it.</summary>
        public const float ColumnStep = 0.03f;

        /// <summary>Whether a shape lies in the column under <paramref name="x"/> (from <paramref name="gap"/> above the skin
        /// up to <paramref name="x"/>, height <paramref name="h"/>); <paramref name="target"/> is then the height of its
        /// underside there (at least the gap).</summary>
        private bool UnderHand(Vector3 x, Vector3 n, float h, float gap, IReadOnlyList<Shape> shapes, out float target)
        {
            target = 0f;
            var bottom = x - n * (h - Mathf.Min(h, gap));
            var lo3 = Vector3.Min(bottom, x); var hi3 = Vector3.Max(bottom, x);
            int ns = shapes.Count;
            var box = _box;
            _column.Clear();
            for (int s = 0; s < ns; s++)
            {
                int o = s * 6;
                if (hi3.x < box[o] || hi3.y < box[o + 1] || hi3.z < box[o + 2] || lo3.x > box[o + 3] || lo3.y > box[o + 4] || lo3.z > box[o + 5]) continue;
                _column.Add(s);
            }
            if (_column.Count == 0) return false;
            bool Inside(float t)
            {
                var q = x - n * (h - t);
                foreach (int s in _column) if (shapes[s].Push(q, 0f, out _)) return true;
                return false;
            }
            if (h <= gap)
            {
                // On the skin already: under a hand if the hand reaches it here.
                if (!Inside(h)) return false;
                target = gap;
                return true;
            }
            float prev = gap, tIn = -1f;
            for (float t = gap; ; t += ColumnStep)
            {
                if (t > h) t = h;
                if (Inside(t)) { tIn = t; break; }
                prev = t;
                if (t >= h) break;
            }
            if (tIn < 0f) return false;
            if (tIn <= gap) { target = gap; return true; }
            float lo = prev, hi = tIn;
            for (int k = 0; k < 8; k++) { float mid = 0.5f * (lo + hi); if (Inside(mid)) hi = mid; else lo = mid; }
            target = lo;
            return true;
        }

        private readonly List<int> _column = new List<int>();

        /// <summary>For fabric moved after <see cref="Collide"/> (same shapes, same frame): whether a hand lies in the column
        /// under <paramref name="x"/> (height <paramref name="h"/> above the skin along <paramref name="n"/>), and the height
        /// of its underside there.</summary>
        public bool PressUnder(Vector3 x, Vector3 n, float h, float gap, IReadOnlyList<Shape> shapes, out float target)
        {
            target = 0f;
            if (_box.Length < shapes.Count * 6) return false;
            return UnderHand(x, n, h, gap, shapes, out target);
        }

        /// <summary>The push, lengthened along the skin normal where it would leave the vertex closer to the skin than the gap.</summary>
        private static Vector3 Clamp(int i, Vector3 push, Vector3[] pos, Vector3[] skinUnder, Vector3[] skinNrm, float gap)
        {
            var n = skinNrm[i];
            if (n == Vector3.zero) return push;
            float h = Vector3.Dot(pos[i] + push - skinUnder[i], n);
            return h < gap ? push + n * (gap - h) : push;
        }
    }
}
