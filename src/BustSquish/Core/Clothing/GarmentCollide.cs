using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Clothing
{
    /// <summary>Fabric pushed by what presses it: fabric over a hand that lies on the skin goes under it; a bound garment
    /// vertex inside a collider otherwise goes to its surface, never
    /// closer to the skin under it than the garment's gap; the push carries its neighbours along over the garment's own
    /// edges, fading to nothing at the smoothing radius, so a pressed string dips smoothly instead of spiking.</summary>
    public sealed class GarmentCollide
    {
        private readonly int[] _nbStart, _nb;
        private readonly float[] _dist, _val;
        private readonly int[] _src;
        private readonly Vector3[] _p0;
        private readonly List<int> _touched = new List<int>();
        // Max-heap of (strength, vertex) in plain arrays (List indexers are calls in Unity's Mono).
        private float[] _heapV = new float[64];
        private int[] _heapN = new int[64];
        private int _heapCount;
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
            _dist = new float[count]; _val = new float[count]; _src = new int[count]; _p0 = new Vector3[count];
            for (int i = 0; i < count; i++) { _dist[i] = float.MaxValue; _val[i] = -1f; }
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
            ShapesTotal += ns;
            LastBoxChecks = 0;
            BuildGrid(ns, all);
            for (int i = 0; i < n; i++)
            {
                if (!bound[i]) continue;
                var x = pos[i];
                // Quick reject on the column from the skin under the vertex up to it (a hand under the fabric counts).
                long tq0 = Detail ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                var su = skinUnder[i]; var nn = skinNrm[i];
                bool noNrm = nn.x == 0f && nn.y == 0f && nn.z == 0f;
                var cl = noNrm ? x : new Vector3(Mathf.Min(x.x, su.x), Mathf.Min(x.y, su.y), Mathf.Min(x.z, su.z));
                var ch = noNrm ? x : new Vector3(Mathf.Max(x.x, su.x), Mathf.Max(x.y, su.y), Mathf.Max(x.z, su.z));
                Near(cl, ch, _near);
                long tq1 = Detail ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; NearTicks += tq1 - tq0;
                if (_near.Count == 0) continue;
                PassedTotal++;
                bool moved = false, underHand = false;
                // A hand between the skin and the fabric presses the fabric down: it goes under the hand (to the hand's
                // underside, at least the gap above the skin), never over it. Fabric already under it stays.
                if (!noNrm)
                {
                    float h = (x.x - su.x) * nn.x + (x.y - su.y) * nn.y + (x.z - su.z) * nn.z;
                    if (UnderHand(x, nn, h, gap, shapes, _near, out float target))
                    {
                        underHand = true;
                        if (target < h) { x -= nn * (h - target); moved = true; }
                    }
                }
                long tq2 = Detail ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; UnderTicks += tq2 - tq1;
                if (!underHand)
                for (int pass = 0; pass < 2; pass++)
                {
                    bool now = false;
                    // Pushed on in the second pass: it may have left the column's neighbourhood.
                    if (pass > 0) Near(x, x, _near);
                    for (int qi = 0; qi < _near.Count; qi++)
                    {
                        int s = _near[qi];
                        int o = s * 6;
                        if (x.x < _box[o] || x.y < _box[o + 1] || x.z < _box[o + 2] || x.x > _box[o + 3] || x.y > _box[o + 4] || x.z > _box[o + 5]) continue;
                        if (!shapes[s].Push(x, 0f, out var t)) continue;
                        if ((t - x).sqrMagnitude > 1e-12f) { x = t; now = true; moved = true; }
                    }
                    if (!now) break;
                }
                if (Detail) PassTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tq2;
                if (!moved) continue;
                outPush[i] = Clamp(i, x - pos[i], pos, skinUnder, skinNrm, gap);
                _hit.Add(i);
            }
            if (_hit.Count == 0 || smoothRadius <= 0f) return _hit.Count;
            long carry0 = System.Diagnostics.Stopwatch.GetTimestamp();
            HitsTotal += _hit.Count;

            // Carry the direct pushes to the neighbours within the radius (distance along the garment's edges), all at once:
            // the strongest reach first, each vertex keeps the strongest push that reaches it (fading to nothing at the radius).
            LastVisits = 0;
            _touched.Clear(); _heapCount = 0;
            foreach (int h in _hit)
            {
                var p0 = outPush[h];
                float l0 = p0.magnitude;
                _p0[h] = p0;
                if (l0 <= 0f || l0 <= _val[h]) continue;
                if (_val[h] < 0f) _touched.Add(h);
                _val[h] = l0; _src[h] = h; _dist[h] = 0f;
                HeapPush(l0, h);
            }
            while (_heapCount > 0)
            {
                HeapPop(out float val, out int v);
                if (val != _val[v]) continue; // overtaken since queued
                LastVisits++;
                int src = _src[v];
                float strength = _p0[src].magnitude;
                for (int k = _nbStart[v]; k < _nbStart[v + 1]; k++)
                {
                    int u = _nb[k];
                    if (!bound[u]) continue;
                    var pu = pos[u]; var pv = pos[v];
                    float ex = pu.x - pv.x, ey = pu.y - pv.y, ez = pu.z - pv.z;
                    float d = _dist[v] + Mathf.Sqrt(ex * ex + ey * ey + ez * ez);
                    if (d >= smoothRadius) continue;
                    float m = strength * (1f - d / smoothRadius);
                    if (m <= _val[u]) continue;
                    if (_val[u] < 0f) _touched.Add(u);
                    _val[u] = m; _src[u] = src; _dist[u] = d;
                    HeapPush(m, u);
                }
            }
            foreach (int u in _touched)
            {
                int src = _src[u];
                if (src != u)
                {
                    var carried = _p0[src] * (1f - _dist[u] / smoothRadius);
                    if (carried.sqrMagnitude > outPush[u].sqrMagnitude) outPush[u] = Clamp(u, carried, pos, skinUnder, skinNrm, gap);
                }
                _val[u] = -1f; _dist[u] = float.MaxValue;
            }
            CarryTicks += System.Diagnostics.Stopwatch.GetTimestamp() - carry0;
            VisitsTotal += LastVisits;
            return _hit.Count;
        }

        /// <summary>Max-heap of (strength, vertex).</summary>
        private void HeapPush(float v, int node)
        {
            if (_heapCount == _heapV.Length) { System.Array.Resize(ref _heapV, _heapCount * 2); System.Array.Resize(ref _heapN, _heapCount * 2); }
            int i = _heapCount++;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_heapV[parent] >= v) break;
                _heapV[i] = _heapV[parent]; _heapN[i] = _heapN[parent];
                i = parent;
            }
            _heapV[i] = v; _heapN[i] = node;
        }

        private void HeapPop(out float v, out int node)
        {
            v = _heapV[0]; node = _heapN[0];
            int last = --_heapCount;
            float lv = _heapV[last]; int ln = _heapN[last];
            if (last == 0) return;
            int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= last) break;
                if (c + 1 < last && _heapV[c + 1] > _heapV[c]) c++;
                if (_heapV[c] <= lv) break;
                _heapV[i] = _heapV[c]; _heapN[i] = _heapN[c];
                i = c;
            }
            _heapV[i] = lv; _heapN[i] = ln;
        }

        /// <summary>Steps (world units: 3 mm) along the column from the skin up to a vertex when looking for a hand in it.</summary>
        public const float ColumnStep = 0.03f;

        /// <summary>Whether a shape lies in the column under <paramref name="x"/> (from <paramref name="gap"/> above the skin
        /// up to <paramref name="x"/>, height <paramref name="h"/>); <paramref name="target"/> is then the height of its
        /// underside there (at least the gap).</summary>
        /// <param name="near">Shapes whose box overlaps the whole column (skin up to x) — or null to look them up.</param>
        private bool UnderHand(Vector3 x, Vector3 n, float h, float gap, IReadOnlyList<Shape> shapes, List<int>? near, out float target)
        {
            target = 0f;
            float down = h - Mathf.Min(h, gap);
            float bx = x.x - n.x * down, by = x.y - n.y * down, bz = x.z - n.z * down;
            var lo3 = new Vector3(Mathf.Min(bx, x.x), Mathf.Min(by, x.y), Mathf.Min(bz, x.z));
            var hi3 = new Vector3(Mathf.Max(bx, x.x), Mathf.Max(by, x.y), Mathf.Max(bz, x.z));
            if (near == null) Near(lo3, hi3, _column);
            else
            {
                _column.Clear();
                for (int qi = 0; qi < near.Count; qi++)
                {
                    int sh = near[qi];
                    int o = sh * 6;
                    if (hi3.x < _box[o] || hi3.y < _box[o + 1] || hi3.z < _box[o + 2] || lo3.x > _box[o + 3] || lo3.y > _box[o + 4] || lo3.z > _box[o + 5]) continue;
                    _column.Add(sh);
                }
            }
            ColumnShapesTotal += _column.Count;
            if (_column.Count == 0) return false;
            if (h <= gap)
            {
                // On the skin already: under a hand if the hand reaches it here.
                for (int c = 0; c < _column.Count; c++) if (shapes[_column[c]].Push(x, 0f, out _)) { target = gap; return true; }
                return false;
            }
            // The shapes are convex: along the column each is inside on one stretch, within its box. Search each only where
            // the column crosses its box (3 mm steps), keep the lowest entry, then refine that one.
            float best = float.MaxValue, bestPrev = 0f; int bestShape = -1;
            for (int c = 0; c < _column.Count; c++)
            {
                int s = _column[c];
                if (!Clip(x, n, h, gap, s, out float t0, out float t1) || t0 >= best) continue;
                float prev = t0;
                for (float t = t0; ; t += ColumnStep)
                {
                    if (t > t1) t = t1;
                    if (t >= best) break;
                    CallsTotal++;
                    float d = h - t;
                    if (shapes[s].Push(new Vector3(x.x - n.x * d, x.y - n.y * d, x.z - n.z * d), 0f, out _)) { best = t; bestPrev = prev; bestShape = s; break; }
                    prev = t;
                    if (t >= t1) break;
                }
            }
            if (bestShape < 0) return false;
            if (best <= gap) { target = gap; return true; }
            float lo = bestPrev, hi = best;
            if (lo < best)
                for (int k = 0; k < 8; k++)
                {
                    float mid = 0.5f * (lo + hi);
                    float d = h - mid;
                    if (shapes[bestShape].Push(new Vector3(x.x - n.x * d, x.y - n.y * d, x.z - n.z * d), 0f, out _)) hi = mid; else lo = mid;
                }
            target = lo;
            return true;
        }

        /// <summary>The stretch [t0, t1] of the column (heights gap..h above the skin, point x − n·(h − t)) inside shape
        /// <paramref name="s"/>'s box.</summary>
        /// <summary>Dev: time spent carrying pushes to neighbours, direct hits, and vertices visited while carrying.</summary>
        /// <summary>Dev: ticks in looking up near shapes, in the under-the-hand search, in the push passes.</summary>
        /// <summary>Dev: time the per-vertex parts (near/under/passes); off, the hot loop reads no clock.</summary>
        public static bool Detail;
        public static long NearTicks, UnderTicks, PassTicks;
        public static long CarryTicks, HitsTotal, VisitsTotal, ShapesTotal, PassedTotal, ColumnShapesTotal, CallsTotal;

        /// <summary>Vertices visited while carrying the pushes in the last <see cref="Collide"/>.</summary>
        public int LastVisits { get; private set; }

        /// <summary>Shape boxes compared against vertices or columns in the last <see cref="Collide"/>.</summary>
        public int LastBoxChecks { get; private set; }

        /// <summary>Dev: search the whole column for every shape (the old way), for comparison.</summary>
        public static bool FullColumn;

        private bool Clip(Vector3 x, Vector3 n, float h, float gap, int s, out float t0, out float t1)
        {
            t0 = gap; t1 = h;
            if (FullColumn) return true;
            int o = s * 6;
            // Per axis (no Vector3 indexer: a switch per read in Unity's Mono).
            return Axis(x.x, n.x, h, _box[o], _box[o + 3], ref t0, ref t1)
                && Axis(x.y, n.y, h, _box[o + 1], _box[o + 4], ref t0, ref t1)
                && Axis(x.z, n.z, h, _box[o + 2], _box[o + 5], ref t0, ref t1);
        }

        private static bool Axis(float xa, float na, float h, float mn, float mx, ref float t0, ref float t1)
        {
            // Point at height t: x[a] − n[a]·h + n[a]·t.
            float p0 = xa - na * h, d = na;
            if (Mathf.Abs(d) < 1e-9f) return !(p0 < mn || p0 > mx);
            float ta = (mn - p0) / d, tb = (mx - p0) / d;
            if (ta > tb) { float tmp = ta; ta = tb; tb = tmp; }
            if (ta > t0) t0 = ta;
            if (tb < t1) t1 = tb;
            return !(t0 > t1);
        }

        private readonly List<int> _column = new List<int>(), _near = new List<int>();

        // Coarse grid over the shapes' boxes (rebuilt each Collide): each cell lists the shapes whose box reaches into it.
        private const int GridMax = 16;
        private Vector3 _gMin, _gMax;
        private float _gCell;
        private int _gx, _gy, _gz, _gridShapes = -1, _stampNow;
        private int[] _cellStart = new int[0], _cellItems = new int[0], _stamp = new int[0];

        private void BuildGrid(int ns, Box3 all)
        {
            _gridShapes = ns;
            _gMin = all.Min; _gMax = all.Max;
            var ext = all.Max - all.Min;
            _gCell = Mathf.Max(Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z)) / GridMax, 1e-4f);
            _gx = Mathf.Clamp(Mathf.CeilToInt(ext.x / _gCell), 1, GridMax);
            _gy = Mathf.Clamp(Mathf.CeilToInt(ext.y / _gCell), 1, GridMax);
            _gz = Mathf.Clamp(Mathf.CeilToInt(ext.z / _gCell), 1, GridMax);
            int cells = _gx * _gy * _gz;
            if (_cellStart.Length < cells + 1) _cellStart = new int[cells + 1];
            System.Array.Clear(_cellStart, 0, cells + 1);
            if (_stamp.Length < ns) { _stamp = new int[ns]; _stampNow = 0; }
            // Count, prefix, fill (two passes over each shape's cell range).
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    for (int c = 0; c < cells; c++) _cellStart[c + 1] += _cellStart[c];
                    if (_cellItems.Length < _cellStart[cells]) _cellItems = new int[_cellStart[cells]];
                    for (int c = cells; c > 0; c--) _cellStart[c] = _cellStart[c - 1];
                    _cellStart[0] = 0;
                }
                for (int sh = 0; sh < ns; sh++)
                {
                    int o = sh * 6;
                    int x0 = Cell(_box[o], 0), x1 = Cell(_box[o + 3], 0), y0 = Cell(_box[o + 1], 1), y1 = Cell(_box[o + 4], 1);
                    int z0 = Cell(_box[o + 2], 2), z1 = Cell(_box[o + 5], 2);
                    for (int z = z0; z <= z1; z++)
                        for (int y = y0; y <= y1; y++)
                            for (int x = x0; x <= x1; x++)
                            {
                                int c = (z * _gy + y) * _gx + x;
                                if (pass == 0) _cellStart[c + 1]++;
                                else _cellItems[_cellStart[c + 1]++] = sh;
                            }
                }
            }
        }

        private int Cell(float v, int axis)
        {
            float m = axis == 0 ? _gMin.x : axis == 1 ? _gMin.y : _gMin.z;
            int dim = axis == 0 ? _gx : axis == 1 ? _gy : _gz;
            int c = (int)((v - m) / _gCell);
            return c < 0 ? 0 : c >= dim ? dim - 1 : c;
        }

        /// <summary>The shapes whose box overlaps [lo, hi], each once.</summary>
        private void Near(Vector3 lo, Vector3 hi, List<int> into)
        {
            into.Clear();
            if (hi.x < _gMin.x || hi.y < _gMin.y || hi.z < _gMin.z || lo.x > _gMax.x || lo.y > _gMax.y || lo.z > _gMax.z) return;
            if (++_stampNow == int.MaxValue) { System.Array.Clear(_stamp, 0, _stamp.Length); _stampNow = 1; }
            int x0 = Cell(lo.x, 0), x1 = Cell(hi.x, 0), y0 = Cell(lo.y, 1), y1 = Cell(hi.y, 1), z0 = Cell(lo.z, 2), z1 = Cell(hi.z, 2);
            var box = _box;
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int c = (z * _gy + y) * _gx + x;
                        for (int k = _cellStart[c]; k < _cellStart[c + 1]; k++)
                        {
                            int sh = _cellItems[k];
                            if (_stamp[sh] == _stampNow) continue;
                            _stamp[sh] = _stampNow;
                            LastBoxChecks++;
                            int o = sh * 6;
                            if (hi.x < box[o] || hi.y < box[o + 1] || hi.z < box[o + 2] || lo.x > box[o + 3] || lo.y > box[o + 4] || lo.z > box[o + 5]) continue;
                            into.Add(sh);
                        }
                    }
        }

        /// <summary>For fabric moved after <see cref="Collide"/> (same shapes, same frame): whether a hand lies in the column
        /// under <paramref name="x"/> (height <paramref name="h"/> above the skin along <paramref name="n"/>), and the height
        /// of its underside there.</summary>
        public bool PressUnder(Vector3 x, Vector3 n, float h, float gap, IReadOnlyList<Shape> shapes, out float target)
        {
            target = 0f;
            if (_gridShapes != shapes.Count) return false;
            return UnderHand(x, n, h, gap, shapes, null, out target);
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
