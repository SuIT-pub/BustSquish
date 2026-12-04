using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Quasi-static squish of the breast region, per weld group: contacts are pushed onto the collider
    /// surfaces, the dent spreads softly over the surface, and a share of the lost volume bulges out around it.
    /// Allocation-free per call after construction. Hot loops use flat floats (Unity's Mono does not inline Vector3
    /// operators).</summary>
    public sealed class SquishSolver
    {
        private readonly RegionTopology _t;
        private readonly int _gc;
        private readonly float[] _mask;                    // per group
        private readonly float[] _avgEdge, _decay;         // per group
        private readonly float[] _nbW;                     // per CSR neighbour entry: area weight, normalised per row
        private readonly Vector3[] _pos, _nrm;
        private readonly float[] _dx, _dy, _dz, _tx, _ty, _tz;
        private readonly bool[] _pinned, _clip;
        private readonly int[] _hops;
        private readonly int[] _active;
        private readonly Vector3[] _out;
        private readonly List<Shape> _near = new List<Shape>();
        private Box3[] _nearBounds = new Box3[16];
        private bool _edgesMeasured;
        private float _meanEdge;
        private float _decayRadius = -1f;

        /// <summary>Offsets shorter than this (0.01 mm in world units) are dropped: invisible, but they would cost normals and writes.</summary>
        public const float MinOffset = 1e-4f;

        /// <summary>Per group: the contact push before the Max-depth limits (zero without contact). Valid after Solve.</summary>
        public Vector3[] RawPush => _raw;
        /// <summary>Per group: index into the shapes passed to Solve of the shape that gave <see cref="RawPush"/>, −1 without contact.</summary>
        public int[] RawShape => _rawShape;
        private Vector3[] _raw = new Vector3[0];
        private int[] _rawShape = new int[0];
        private readonly List<int> _nearIdx = new List<int>();
        /// <summary>Dev switch (A/B): keep the skin on the body side of a collider that passed it.</summary>
        public static bool KeepSide = true;
        private Vector3[] _prevRaw = new Vector3[0];
        private int[] _prevShape = new int[0];
        private int[] _prevSrc = new int[0], _rawSrc = new int[0];
        private Vector3[] _n0 = new Vector3[0];

        /// <summary>The relaxed dent field of the last Solve (before mask and bulge): the next Solve starts from it.</summary>
        private readonly float[] _fx, _fy, _fz;
        private bool _hasPrev;

        /// <summary>Dev statistics of the last Solve: shapes near, contact groups, relaxed groups, iterations.</summary>
        public int LastNear, LastActive, LastIters;
        public float LastLost, LastWsum;
        public float MeanEdge => _meanEdge;
        /// <summary>Dev: accumulated ticks per section (prep, contacts, hops, relax, bulge, reproject+out).</summary>
        public readonly long[] SectionTicks = new long[6];
        private readonly System.Diagnostics.Stopwatch _sw = new System.Diagnostics.Stopwatch();
        private long _mark;
        private void Tick(int i) { long t = _sw.ElapsedTicks; SectionTicks[i] += t - _mark; _mark = t; }
        private Box3 _nearUnion;
        private float[] _ringSin = new float[0];

        public SquishSolver(RegionTopology topology, float[] maskPerVertex)
        {
            _t = topology;
            int g = _gc = topology.GroupCount;
            _mask = new float[g];
            for (int i = 0; i < g; i++) _mask[i] = maskPerVertex[topology.Rep[i]];
            _pos = new Vector3[g]; _nrm = new Vector3[g]; _out = new Vector3[g];
            _dx = new float[g]; _dy = new float[g]; _dz = new float[g];
            _tx = new float[g]; _ty = new float[g]; _tz = new float[g];
            _pinned = new bool[g]; _clip = new bool[g];
            _raw = new Vector3[g]; _rawShape = new int[g]; _prevRaw = new Vector3[g]; _prevShape = new int[g]; _prevSrc = new int[g]; _rawSrc = new int[g]; _n0 = new Vector3[g];
            for (int i = 0; i < g; i++) _rawShape[i] = -1;
            _hops = new int[g];
            _active = new int[g];
            _avgEdge = new float[g]; // measured from world positions on the first Solve
            _decay = new float[g];
            _fx = new float[g]; _fy = new float[g]; _fz = new float[g];

            _nbW = new float[topology.NbIdx.Length];
            for (int a = 0; a < g; a++)
            {
                float sum = 0f;
                for (int k = topology.NbStart[a]; k < topology.NbStart[a + 1]; k++) sum += topology.Area[topology.NbIdx[k]];
                for (int k = topology.NbStart[a]; k < topology.NbStart[a + 1]; k++)
                    _nbW[k] = sum > 0f ? topology.Area[topology.NbIdx[k]] / sum : 0f;
            }
        }

        private void MeasureEdges()
        {
            double sum = 0; int n = 0;
            for (int a = 0; a < _gc; a++)
            {
                float s = 0f;
                int c = 0;
                for (int k = _t.NbStart[a]; k < _t.NbStart[a + 1]; k++) { s += (_pos[_t.NbIdx[k]] - _pos[a]).magnitude; c++; }
                _avgEdge[a] = c > 0 ? s / c : 0f;
                sum += s; n += c;
            }
            _meanEdge = n > 0 ? (float)(sum / n) : 0.01f;
            _edgesMeasured = true;
        }

        /// <param name="pos">Per region vertex: current world position (without offsets).</param>
        /// <param name="nrm">Per region vertex: current world normal.</param>
        /// <param name="outTarget">Per region vertex: target world offset.</param>
        /// <returns>True if any vertex is in contact.</returns>
        public bool Solve(Vector3[] pos, Vector3[] nrm, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] outTarget)
        {
            int gc = _gc;
            _sw.Restart(); _mark = 0;
            _t.Gather(pos, _pos);
            _t.Gather(nrm, _n0);
            if (!_edgesMeasured) MeasureEdges();

            // Region bounds → shapes that can touch it at all.
            _near.Clear();
            _nearIdx.Clear();
            if (shapes.Count > 0)
            {
                var box = Box3.Empty;
                for (int g = 0; g < gc; g++) box.Encapsulate(_pos[g]);
                box = box.Expanded(p.MaxDepth); // a bulge can move skin into shapes that do not touch it at rest
                for (int s = 0; s < shapes.Count; s++)
                {
                    var b = shapes[s].Bounds.Expanded(p.Skin);
                    if (!b.Overlaps(box)) continue;
                    if (_near.Count == _nearBounds.Length) System.Array.Resize(ref _nearBounds, _nearBounds.Length * 2);
                    _nearBounds[_near.Count] = b;
                    _near.Add(shapes[s]);
                    _nearIdx.Add(s);
                }
            }
            _nearUnion = Box3.Empty;
            for (int s = 0; s < _near.Count; s++) { _nearUnion.Encapsulate(_nearBounds[s].Min); _nearUnion.Encapsulate(_nearBounds[s].Max); }
            Tick(0);

            // 1. Contacts.
            bool any = false;
            for (int g = 0; g < gc; g++)
            {
                _dx[g] = _dy[g] = _dz[g] = 0f;
                _pinned[g] = false;
                _prevRaw[g] = _raw[g];
                _prevSrc[g] = _rawSrc[g];
                _prevShape[g] = _rawShape[g];
                _raw[g] = Vector3.zero;
                _rawShape[g] = -1; _rawSrc[g] = 0;
                if (_mask[g] <= 0f || _near.Count == 0) continue;
                var pg = _pos[g];
                if (!DeepestPush(pg, _prevRaw[g], _prevShape[g], _prevSrc[g], _n0[g], p.Skin, out var target, out int nearIdx)) continue;
                float x = target.x - pg.x, y = target.y - pg.y, z = target.z - pg.z;
                _raw[g] = new Vector3(x, y, z);
                _rawShape[g] = _nearIdx[nearIdx];
                _rawSrc[g] = _near[nearIdx].SourceId;
                float m = Mathf.Sqrt(x * x + y * y + z * z);
                if (m > p.MaxDepth) { float k = DepthScale(m, p.MaxDepth); x *= k; y *= k; z *= k; }
                _dx[g] = x; _dy[g] = y; _dz[g] = z;
                _pinned[g] = true;
                any = true;
            }
            LastNear = _near.Count;
            Tick(1);
            if (!any)
            {
                for (int i = 0; i < outTarget.Length; i++) outTarget[i] = Vector3.zero;
                _hasPrev = false;
                return false;
            }

            // 2. Spread: screened relaxation over the zone around the contacts.
            float radius = p.FalloffRadius;
            if (radius != _decayRadius)
            {
                for (int g = 0; g < gc; g++) _decay[g] = Mathf.Exp(-_avgEdge[g] / radius);
                _decayRadius = radius;
            }
            int reach = Mathf.Clamp(Mathf.CeilToInt(2f * radius / Mathf.Max(_meanEdge, 1e-4f)), 4, 40);
            _t.HopDistance(_pinned, reach, _hops);
            GatherNormals(nrm);
            int na = 0;
            for (int g = 0; g < gc; g++)
            {
                if (_hops[g] == int.MaxValue || _pinned[g] || _mask[g] <= 0f) continue;
                _active[na++] = g;
                // Warm start: the field moves little from frame to frame, so a few sweeps keep it converged.
                if (_hasPrev) { _dx[g] = _fx[g]; _dy[g] = _fy[g]; _dz[g] = _fz[g]; }
            }
            int iters = _hasPrev ? Mathf.Max(3, (reach + 3) / 4) : reach;
            LastActive = na; LastIters = iters;
            Tick(2);
            var nbStart = _t.NbStart;
            var nbIdx = _t.NbIdx;
            for (int it = 0; it < iters; it++)
            {
                for (int q = 0; q < na; q++)
                {
                    int g = _active[q];
                    float sx = 0f, sy = 0f, sz = 0f;
                    for (int k = nbStart[g]; k < nbStart[g + 1]; k++)
                    {
                        int n = nbIdx[k];
                        float w = _nbW[k];
                        sx += _dx[n] * w; sy += _dy[n] * w; sz += _dz[n] * w;
                    }
                    float d = _decay[g];
                    _tx[g] = sx * d; _ty[g] = sy * d; _tz[g] = sz * d;
                }
                for (int q = 0; q < na; q++)
                {
                    int g = _active[q];
                    _dx[g] = _tx[g]; _dy[g] = _ty[g]; _dz[g] = _tz[g];
                }
            }

            for (int g = 0; g < gc; g++) { _fx[g] = _dx[g]; _fy[g] = _dy[g]; _fz[g] = _dz[g]; }
            _hasPrev = true;
            Tick(3);

            // Dent is limited by the mask (region edge fades out).
            for (int g = 0; g < gc; g++) { float m = _mask[g]; _dx[g] *= m; _dy[g] *= m; _dz[g] *= m; }

            // 3. Nothing the dent moved may end up inside a collider (before the volume is counted).
            Reproject(p.Skin, p.MaxDepth, false);

            // 4. Bulge: give back a share of the pushed-in volume in a ring around the contacts.
            if (p.BulgeShare > 0f)
            {
                var area = _t.Area;
                float lost = 0f;
                for (int g = 0; g < gc; g++)
                {
                    var n = _nrm[g];
                    float inward = -(_dx[g] * n.x + _dy[g] * n.y + _dz[g] * n.z);
                    if (inward > 0f) lost += inward * area[g];
                }
                // The ring sits outside the dent's own falloff (where the relaxed field has mostly decayed), from a
                // third of the reach to the full reach, with a sine profile across it.
                int ring = reach;
                int ringStart = Mathf.Max(1, reach / 3);
                if (_ringSin.Length != ring + 1)
                {
                    _ringSin = new float[ring + 1];
                    for (int h = ringStart; h <= ring; h++) _ringSin[h] = Mathf.Sin(Mathf.PI * (h - ringStart + 1) / (ring - ringStart + 2));
                }
                float wsum = 0f;
                for (int g = 0; g < gc; g++)
                {
                    int h = _hops[g];
                    if (_pinned[g] || h == int.MaxValue || h > ring || _ringSin[h] == 0f) continue;
                    wsum += _ringSin[h] * _mask[g] * area[g];
                }
                LastLost = lost; LastWsum = wsum;
                if (lost > 0f && wsum > 0f)
                {
                    for (int g = 0; g < gc; g++) { _tx[g] = _dx[g]; _ty[g] = _dy[g]; _tz[g] = _dz[g]; }
                    AddBulge(p.BulgeShare * lost / wsum, false);
                    Reproject(p.Skin, p.MaxDepth, true);
                    // Where a collider clipped the bulge, give the clipped volume to the rest of the ring (once).
                    float clipped = 0f, free = 0f;
                    for (int g = 0; g < gc; g++)
                    {
                        int h = _hops[g];
                        if (_pinned[g] || h == int.MaxValue || h > ring || _ringSin[h] == 0f) continue;
                        var n = _nrm[g];
                        float want = (p.BulgeShare * lost / wsum) * _ringSin[h] * _mask[g];
                        float got = (_dx[g] - _tx[g]) * n.x + (_dy[g] - _ty[g]) * n.y + (_dz[g] - _tz[g]) * n.z;
                        _clip[g] = got < want * 0.999f;
                        if (_clip[g]) clipped += (want - got) * area[g];
                        else free += _ringSin[h] * _mask[g] * area[g];
                    }
                    if (clipped > 0f && free > 0f)
                    {
                        AddBulge(clipped / free, true);
                        Reproject(p.Skin, p.MaxDepth, true);
                    }
                }
            }

            Tick(4);
            const float min2 = MinOffset * MinOffset;
            float max2 = p.MaxDepth * p.MaxDepth;
            for (int g = 0; g < gc; g++)
            {
                float x = _dx[g], y = _dy[g], z = _dz[g];
                float l2 = x * x + y * y + z * z;
                if (l2 > max2) { float k = p.MaxDepth / Mathf.Sqrt(l2); x *= k; y *= k; z *= k; } // a squeezed bulge too
                _out[g] = l2 < min2 ? Vector3.zero : new Vector3(x, y, z);
            }
            _t.Scatter(_out, outTarget);
            Tick(5);
            return true;
        }

        /// <summary>Moves groups whose offset leaves them inside a collider back onto its surface (pinned groups are
        /// already there). With <paramref name="ringOnly"/> only the bulge ring is checked.</summary>
        private void AddBulge(float k, bool skipClipped)
        {
            for (int g = 0; g < _gc; g++)
            {
                int h = _hops[g];
                if (_pinned[g] || h == int.MaxValue || h >= _ringSin.Length || _ringSin[h] == 0f) continue;
                if (skipClipped && _clip[g]) continue;
                float a = k * _ringSin[h] * _mask[g];
                var n = _nrm[g];
                _dx[g] += n.x * a; _dy[g] += n.y * a; _dz[g] += n.z * a;
            }
        }

        /// <summary>Scale for a contact push of length <paramref name="m"/>: full up to maxDepth, then fading to nothing at
        /// twice that. Skin that deep inside a collider is hidden in it (another body standing in this one); pushing it
        /// maxDepth in whatever direction only crumples it.</summary>
        public static float DepthScale(float m, float maxDepth)
        {
            if (m <= maxDepth) return 1f;
            if (m >= 2f * maxDepth) return 0f;
            return maxDepth * (2f - m / maxDepth) / m;
        }

        private void Reproject(float skin, float maxDepth, bool ringOnly)
        {
            for (int g = 0; g < _gc; g++)
            {
                if (_pinned[g] || (_dx[g] == 0f && _dy[g] == 0f && _dz[g] == 0f)) continue;
                if (ringOnly)
                {
                    int h = _hops[g];
                    if (h == int.MaxValue || h >= _ringSin.Length || _ringSin[h] == 0f) continue;
                }
                var pg = _pos[g];
                if (!DeepestPush(new Vector3(pg.x + _dx[g], pg.y + _dy[g], pg.z + _dz[g]), _raw[g] != Vector3.zero ? _raw[g] : _prevRaw[g],
                        _raw[g] != Vector3.zero ? _rawShape[g] : _prevShape[g], _raw[g] != Vector3.zero ? _rawSrc[g] : _prevSrc[g],
                        _n0[g], skin, out var target, out _)) continue;
                float m = _mask[g];
                float x = (target.x - pg.x) * m, y = (target.y - pg.y) * m, z = (target.z - pg.z) * m;
                // Deep inside a thick collider (another body standing in this one) the surface can be far away: no
                // further than a contact may push.
                float len = Mathf.Sqrt(x * x + y * y + z * z);
                if (len > maxDepth) { float k = maxDepth / len; x *= k; y *= k; z *= k; }
                _dx[g] = x; _dy[g] = y; _dz[g] = z;
            }
        }

        /// <param name="side">The push this skin point got last frame (zero if none).</param>
        /// <param name="sideShape">Index (into the solve's shapes) of the collider that gave it: the history holds only for
        /// that collider (squeezed between two, the deepest can change from frame to frame).</param>
        /// <param name="sideSource">Its source id too, in case the shape list changed order.</param>
        /// <param name="normal">The skin's outward normal at rest.</param>
        /// <remarks>A collider pressed deeper than its radius passes the skin point: its nearest surface then lies in front,
        /// and the skin would jump over it (the finger vanishes under the skin). With last frame's push as history, the
        /// skin keeps to the body side: when the push turns from into the body to out of it, it goes along −normal;
        /// when it turns by more than 60° in one frame (right at the core), it keeps last frame's direction. Without
        /// history (a contact that starts deep, as on a pose load) the nearest surface wins.</remarks>
        private bool DeepestPush(Vector3 point, Vector3 side, int sideShape, int sideSource, Vector3 normal, float skin, out Vector3 best, out int bestIndex)
        {
            best = point;
            bestIndex = -1;
            ref var u = ref _nearUnion;
            if (point.x < u.Min.x || point.x > u.Max.x || point.y < u.Min.y || point.y > u.Max.y || point.z < u.Min.z || point.z > u.Max.z) return false;
            float bestDepth = -1f;
            for (int s = 0; s < _near.Count; s++)
            {
                ref var b = ref _nearBounds[s];
                if (point.x < b.Min.x || point.x > b.Max.x || point.y < b.Min.y || point.y > b.Max.y || point.z < b.Min.z || point.z > b.Max.z) continue;
                if (!_near[s].Push(point, skin, out var t)) continue;
                if (KeepSide && side != Vector3.zero && _nearIdx[s] == sideShape && _near[s].SourceId == sideSource)
                {
                    var d = t - point;
                    if (Vector3.Dot(side, normal) <= 0f && Vector3.Dot(d, normal) > 0f && normal != Vector3.zero)
                        t = _near[s].PushAlong(point, -normal.normalized, skin);
                    else if (Vector3.Dot(d, side) < 0.5f * d.magnitude * side.magnitude)
                        t = _near[s].PushAlong(point, side.normalized, skin);
                }
                float x = t.x - point.x, y = t.y - point.y, z = t.z - point.z;
                float depth = x * x + y * y + z * z;
                if (depth > bestDepth) { bestDepth = depth; best = t; bestIndex = s; }
            }
            return bestDepth >= 0f;
        }

        /// <summary>Unit normal per reached group (average over the group's vertices); others are left stale.</summary>
        private void GatherNormals(Vector3[] nrm)
        {
            var reached = _t.Reached;
            var ms = _t.MemberStart;
            var mi = _t.MemberIdx;
            for (int q = 0; q < _t.ReachedCount; q++)
            {
                int g = reached[q];
                float x = 0f, y = 0f, z = 0f;
                for (int k = ms[g]; k < ms[g + 1]; k++) { var n = nrm[mi[k]]; x += n.x; y += n.y; z += n.z; }
                float len = Mathf.Sqrt(x * x + y * y + z * z);
                _nrm[g] = len > 1e-12f ? new Vector3(x / len, y / len, z / len) : Vector3.up;
            }
        }
    }
}
