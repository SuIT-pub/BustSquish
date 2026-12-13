using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>SPIKE (throwaway): the skin as one net. Per group an offset from its rest point, kept from frame to frame;
    /// each frame a few rounds of: the tissue smooths the offsets and lets them fade (the spread), colliders push the
    /// skin out to their nearest surface from where it is now, and no edge stretches beyond <see cref="MaxStretch"/>.
    /// A collider moving far in one frame is stepped in sub-steps, so the skin is only ever just inside it.</summary>
    public sealed class SkinSolver
    {
        public float MaxStretch = 1.5f;
        public int Rounds = 4;
        public int MaxSubsteps = 8;
        public int MaxArriveSubsteps = 24;
        public byte[]? GroupSide;
        /// <summary>Per group: gap kept from colliders on top of Skin (world units), e.g. the finger gap of a garment over
        /// this skin, so a hand rests on the fabric. Null: none.</summary>
        public float[]? ExtraGap;
        public int LastSubsteps;
        /// <summary>Dev: Stopwatch ticks summed per section (near+arrive, smooth, collide, stretch, out) since the last clear.</summary>
        public static readonly long[] SectionTicks = new long[5];
        /// <summary>Dev: counts since the last clear: candidate shapes listed, pushes tested, ways out found behind a collider.</summary>
        public static long CandTotal, PushTotal, BehindTotal;
        private static long Now => System.Diagnostics.Stopwatch.GetTimestamp();
        /// <summary>Per group, how far a collider pushed it out this frame (zero if none touches it), and which of the
        /// frame's shapes (-1 if none): what the breast gives way to and the hand grips with.</summary>
        public Vector3[] RawPush => _rawPush;
        public int[] RawShape => _rawShape;
        private readonly Vector3[] _rawPush;
        private readonly int[] _rawShape;
        private readonly List<int> _nearIdx = new List<int>();
        private bool _record;

        private readonly RegionTopology _t;
        private readonly int _gc;
        private readonly float[] _mask;
        private readonly Vector3[] _p;
        private readonly float[] _dx, _dy, _dz;
        private readonly float[] _nbW, _edge2, _decay;
        private float _decayFor = -1f;
        private bool _measured;
        private int[] _ea = new int[0], _eb = new int[0];
        private float[] _el = new float[0];
        private readonly List<Shape> _near = new List<Shape>();
        private readonly List<int> _nearKey = new List<int>();
        private readonly List<Vector3> _nearShift = new List<Vector3>();
        private readonly Dictionary<int, Vector3> _prevCenter = new Dictionary<int, Vector3>();
        private readonly Dictionary<int, Vector3> _center = new Dictionary<int, Vector3>();
        private readonly Dictionary<int, int> _srcCount = new Dictionary<int, int>();
        private readonly List<Shifted> _shifted = new List<Shifted>();

        // The window (see SetWindow): the groups solved this frame, the rest held where Hold put them.
        private int[] _act = new int[0];
        private int _actN;
        private readonly bool[] _isAct, _wasAct;
        private bool _window, _windowDirty = true;
        private int[] _edgeAct = new int[0];
        private int _edgeActN;
        /// <summary>Groups solved in the last solve (the whole net: GroupCount).</summary>
        public int LastActive => _actN;

        /// <summary>Solves only these groups from now on (null: the whole net). The others keep the offsets
        /// <see cref="Hold"/> gives them and border the solved ones.</summary>
        public void SetWindow(List<int>? active)
        {
            _windowDirty = true;
            _window = active != null;
            if (active == null) return;
            System.Array.Clear(_isAct, 0, _gc);
            if (_act.Length < active.Count) _act = new int[System.Math.Max(active.Count, 16)];
            _actN = 0;
            foreach (int g in active) if (g >= 0 && g < _gc && !_isAct[g]) { _isAct[g] = true; _act[_actN++] = g; }
        }

        /// <summary>The offsets of the groups held this solve (outside the window); a group that has just come into the
        /// window starts from its held offset too (no jump).</summary>
        public void Hold(Vector3[] groupOffsets)
        {
            if (!_window) return;
            for (int g = 0; g < _gc; g++)
            {
                if (_isAct[g] && _wasAct[g]) continue;
                var o = groupOffsets[g];
                _dx[g] = o.x; _dy[g] = o.y; _dz[g] = o.z;
            }
        }

        /// <summary>The net was not solved for a while (no window): what it remembers is stale. Every group starts from its
        /// held offset next time, and the shapes count as lying where they are then (no sweep from where they were).</summary>
        public void Forget()
        {
            System.Array.Clear(_wasAct, 0, _gc);
            if (_held.Length > 0) System.Array.Clear(_held, 0, _held.Length);
            _prevCenter.Clear();
        }

        private void PrepareWindow()
        {
            if (!_windowDirty) return;
            _windowDirty = false;
            if (!_window)
            {
                if (_act.Length < _gc) _act = new int[_gc];
                for (int g = 0; g < _gc; g++) { _act[g] = g; _isAct[g] = true; }
                _actN = _gc;
            }
            if (_edgeAct.Length < _ea.Length) _edgeAct = new int[_ea.Length];
            _edgeActN = 0;
            for (int k = 0; k < _ea.Length; k++) if (_isAct[_ea[k]] || _isAct[_eb[k]]) _edgeAct[_edgeActN++] = k;
        }

        public SkinSolver(RegionTopology topology, float[] maskPerVertex)
        {
            _t = topology;
            _gc = topology.GroupCount;
            _mask = new float[_gc];
            for (int i = 0; i < _gc; i++) _mask[i] = maskPerVertex[topology.Rep[i]];
            _p = new Vector3[_gc];
            _dx = new float[_gc]; _dy = new float[_gc]; _dz = new float[_gc];
            _nbW = new float[topology.NbIdx.Length];
            _edge2 = new float[_gc]; _decay = new float[_gc];
            _rawPush = new Vector3[_gc]; _rawShape = new int[_gc];
            _isAct = new bool[_gc]; _wasAct = new bool[_gc];
        }

        public bool Solve(Vector3[] pos, Vector3[] nrm, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] outTarget)
        {
            long t0 = Now;
            _t.Gather(pos, _p);
            if (!_measured) Measure();
            float extraMax = 0f;
            if (ExtraGap != null) for (int g = 0; g < _gc && g < ExtraGap.Length; g++) if (ExtraGap[g] > extraMax) extraMax = ExtraGap[g];
            float reach = p.Skin + extraMax;
            if (_gn.Length < _gc) _gn = new Vector3[_gc];
            if (_held.Length < _gc) _held = new bool[_gc];
            _t.Gather(nrm, _gn);
            float lambda = p.SpreadLength;
            if (lambda != _decayFor)
            {
                float inv = 1f / (4f * lambda * lambda);
                for (int g = 0; g < _gc; g++) _decay[g] = 1f / (1f + _edge2[g] * inv);
                _decayFor = lambda;
            }
            PrepareWindow();
            for (int ei = 0; ei < _edgeActN; ei++) { int k = _edgeAct[ei]; _el[k] = (_p[_eb[k]] - _p[_ea[k]]).magnitude; }

            // Near shapes: those whose bounds reach the skin (as it lies now, with its offsets, and at rest).
            var box = Box3.Empty;
            for (int g = 0; g < _gc; g++)
            {
                if (_mask[g] <= 0f) continue;
                box.Encapsulate(_p[g]);
                box.Encapsulate(new Vector3(_p[g].x + _dx[g], _p[g].y + _dy[g], _p[g].z + _dz[g]));
            }
            box = box.Expanded(reach);
            _near.Clear(); _nearKey.Clear(); _nearShift.Clear(); _srcCount.Clear(); _nearIdx.Clear();
            var swap = _prevCenter; // reuse: _center becomes this frame's
            _center.Clear();
            float maxStepRatio = 0f;
            for (int s = 0; s < shapes.Count; s++)
            {
                var sh = shapes[s];
                int src = sh.SourceId, ord = sh.Part;
                if (src != 0 && ord < 0) { _srcCount.TryGetValue(src, out ord); _srcCount[src] = ord + 1; }
                int key = src != 0 ? unchecked(src * 64 + ord) : -1 - s;
                var b = sh.Bounds;
                var c = 0.5f * (b.Min + b.Max);
                _center[key] = c;
                // Reach this frame or last (it may have swept through the skin in between).
                var shift = Vector3.zero;
                if (_prevCenter.TryGetValue(key, out var was)) shift = was - c;
                var bb = b.Expanded(reach);
                var swept = bb; swept.Encapsulate(bb.Min + shift); swept.Encapsulate(bb.Max + shift);
                if (!swept.Overlaps(box)) continue;
                _near.Add(sh); _nearKey.Add(key); _nearShift.Add(shift); _nearIdx.Add(s);
                float th = Mathf.Max(sh.Thickness, 0.02f);
                float r = shift.magnitude / (0.5f * th);
                if (r > maxStepRatio) maxStepRatio = r;
            }
            bool arrived = Arrive(nrm, p.Skin, p.MaxDepth, ref maxStepRatio);
            _prevCenter.Clear();
            foreach (var kv in _center) _prevCenter[kv.Key] = kv.Value;

            long t1 = Now; SectionTicks[0] += t1 - t0;
            int sub = Mathf.Clamp(Mathf.CeilToInt(maxStepRatio), 1, arrived ? MaxArriveSubsteps : MaxSubsteps);
            LastSubsteps = sub;
            while (_shifted.Count < _near.Count) _shifted.Add(new Shifted());
            var cur = new Shape[_near.Count];
            var curBox = new Box3[_near.Count];
            bool any = false;
            for (int k = 1; k <= sub; k++)
            {
                float rest = 1f - (float)k / sub; // share of the way still to go
                for (int s = 0; s < _near.Count; s++)
                {
                    if (rest > 0f && _nearShift[s] != Vector3.zero) { _shifted[s].Set(_near[s], _nearShift[s] * rest); cur[s] = _shifted[s]; }
                    else cur[s] = _near[s];
                    curBox[s] = cur[s].Bounds.Expanded(reach);
                }
                Candidates(curBox);
                for (int r = 0; r < Rounds; r++)
                {
                    long a = Now; Smooth();
                    long b = Now; any |= Collide(cur, curBox, p.Skin, p.MaxDepth);
                    long c = Now; LimitStretch();
                    long d = Now; SectionTicks[1] += b - a; SectionTicks[2] += c - b; SectionTicks[3] += d - c;
                }
                _record = k == sub;
                if (_record) { System.Array.Clear(_rawPush, 0, _gc); for (int g = 0; g < _gc; g++) _rawShape[g] = -1; }
                long e = Now; any |= Collide(cur, curBox, p.Skin, p.MaxDepth); SectionTicks[2] += Now - e;
                _record = false;
            }

            var out_ = new Vector3[_gc];
            bool moved = false;
            for (int g = 0; g < _gc; g++)
            {
                float m = _mask[g];
                var d = new Vector3(_dx[g] * m, _dy[g] * m, _dz[g] * m);
                if (d.sqrMagnitude < 1e-10f) d = Vector3.zero; else moved = true;
                out_[g] = d;
            }
            _t.Scatter(out_, outTarget);
            System.Array.Copy(_isAct, _wasAct, _gc);
            SectionTicks[4] += Now - t1;
            return moved;
        }

        private readonly Vector3[] _n = new Vector3[0];
        private Vector3[] _gn = new Vector3[0];
        /// <summary>Per group: a collider pressed it in the last collide step.</summary>
        private bool[] _held = new bool[0];
        private readonly List<int> _fresh = new List<int>();
        private int[] _root = new int[0];
        private int[] _sides = new int[0];

        /// <summary>Colliders new to the skin (no centre last frame) that already lie in it: they come from outside, the
        /// way out along the skin's normal, swept in over the sub-steps. Overlapping ones in a shared breast move as one
        /// (an arm, upper arm to hand), ones in different breasts on their own ways. Returns whether any arrived.</summary>
        private bool Arrive(Vector3[] nrm, float skin, float maxDepth, ref float maxStepRatio)
        {
            _fresh.Clear();
            for (int s = 0; s < _near.Count; s++) if (!_prevCenter.ContainsKey(_nearKey[s]) && _prevCenter.Count > 0 | _measuredFrames == 0) _fresh.Add(s);
            _measuredFrames++;
            if (_fresh.Count == 0) return false;
            int n = _fresh.Count;
            if (_root.Length < n) { _root = new int[n * 2]; _sides = new int[n * 2]; }
            // Which breasts each lies in, and whether it lies in the skin at all.
            for (int i = 0; i < n; i++)
            {
                _root[i] = i; int sides = 0;
                var sh = _near[_fresh[i]]; var b = sh.Bounds.Expanded(skin);
                for (int ai = 0, g = _actN > 0 ? _act[0] : 0; ai < _actN; g = ++ai < _actN ? _act[ai] : 0)
                {
                    if (_mask[g] <= 0f) continue;
                    var x = new Vector3(_p[g].x + _dx[g], _p[g].y + _dy[g], _p[g].z + _dz[g]);
                    if (!b.Contains(x) || !sh.Push(x, 0f, out _)) continue;
                    sides |= 1 << (GroupSide != null ? GroupSide[g] & 1 : 0);
                }
                _sides[i] = sides;
            }
            int Root(int i) { while (_root[i] != i) i = _root[i] = _root[_root[i]]; return i; }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (!_near[_fresh[i]].Bounds.Overlaps(_near[_fresh[j]].Bounds)) continue;
                    int ri = Root(i), rj = Root(j);
                    if (ri == rj) continue;
                    int si = 0, sj = 0;
                    for (int q = 0; q < n; q++) { int rq = Root(q); if (rq == ri) si |= _sides[q]; else if (rq == rj) sj |= _sides[q]; }
                    if (si != 0 && sj != 0 && (si & sj) == 0) continue;
                    _root[ri] = rj;
                }
            bool any = false;
            for (int r = 0; r < n; r++)
            {
                if (Root(r) != r) continue;
                // The way out: the skin's outward normal where it lies inside, weighted by how deep.
                var dir = Vector3.zero;
                for (int i = 0; i < n; i++)
                {
                    if (Root(i) != r) continue;
                    var sh = _near[_fresh[i]]; var b = sh.Bounds.Expanded(skin);
                    for (int ai = 0, g = _actN > 0 ? _act[0] : 0; ai < _actN; g = ++ai < _actN ? _act[ai] : 0)
                    {
                        if (_mask[g] <= 0f) continue;
                        var x = new Vector3(_p[g].x + _dx[g], _p[g].y + _dy[g], _p[g].z + _dz[g]);
                        if (!b.Contains(x) || !sh.Push(x, 0f, out var t)) continue;
                        dir += _gn[g] * (t - x).magnitude;
                    }
                }
                if (dir.sqrMagnitude < 1e-20f) continue;
                dir.Normalize();
                // How far out until no skin is inside (bisection), at most twice Max depth (else another body standing
                // in this one: left where it is).
                float hi = 2f * maxDepth;
                if (Inside(r, n, dir * hi, skin)) continue;
                float lo = 0f;
                for (int it = 0; it < 14; it++) { float mid = 0.5f * (lo + hi); if (Inside(r, n, dir * mid, skin)) lo = mid; else hi = mid; }
                for (int i = 0; i < n; i++)
                {
                    if (Root(i) != r) continue;
                    int s = _fresh[i];
                    _nearShift[s] = dir * hi;
                    float ratio = hi / (0.5f * Mathf.Max(_near[s].Thickness, 0.02f));
                    if (ratio > maxStepRatio) maxStepRatio = ratio;
                }
                any = true;
            }
            return any;
        }

        private int _measuredFrames;

        private bool Inside(int root, int n, Vector3 off, float skin)
        {
            int Root(int i) { while (_root[i] != i) i = _root[i]; return i; }
            for (int i = 0; i < n; i++)
            {
                if (Root(i) != root) continue;
                var sh = _near[_fresh[i]]; var b = sh.Bounds.Expanded(skin);
                for (int ai = 0, g = _actN > 0 ? _act[0] : 0; ai < _actN; g = ++ai < _actN ? _act[ai] : 0)
                {
                    if (_mask[g] <= 0f) continue;
                    var x = new Vector3(_p[g].x + _dx[g], _p[g].y + _dy[g], _p[g].z + _dz[g]) - off;
                    if (b.Contains(x) && sh.Push(x, 0f, out _)) return true;
                }
            }
            return false;
        }

        /// <summary>Where skin point <paramref name="x"/> inside <paramref name="sh"/> leaves it going against its outward
        /// normal <paramref name="n"/> (bisection; convex shapes).</summary>
        private static Vector3 Behind(Shape sh, Vector3 x, Vector3 n, float skin, ref Box3 box)
        {
            BehindTotal++;
            float hi = (box.Max - box.Min).magnitude, lo = 0f;
            if (sh.Push(x - n * hi, skin, out _)) return x - n * hi;
            for (int it = 0; it < 16; it++) { float mid = 0.5f * (lo + hi); if (sh.Push(x - n * mid, skin, out _)) lo = mid; else hi = mid; }
            return x - n * hi;
        }

        /// <summary>One Gauss-Seidel sweep of the screened Laplacian over the offsets (the tissue: a dent spreads over
        /// about λ and fades); groups off the region (mask 0) stay at rest.</summary>
        private void Smooth()
        {
            var st = _t.NbStart; var ix = _t.NbIdx;
            for (int ai = 0, g = _actN > 0 ? _act[0] : 0; ai < _actN; g = ++ai < _actN ? _act[ai] : 0)
            {
                if (_mask[g] <= 0f) { _dx[g] = _dy[g] = _dz[g] = 0f; continue; }
                float sx = 0f, sy = 0f, sz = 0f;
                for (int k = st[g]; k < st[g + 1]; k++) { int n = ix[k]; float w = _nbW[k]; sx += _dx[n] * w; sy += _dy[n] * w; sz += _dz[n] * w; }
                float d = _decay[g];
                sx *= d; sy *= d; sz *= d;
                if (_held[g])
                {
                    // Pressed by a collider: the tissue around may not pull it out (over a thin finger, out in front of
                    // it); sideways and further in it may move.
                    var n = _gn[g];
                    float out_ = (sx - _dx[g]) * n.x + (sy - _dy[g]) * n.y + (sz - _dz[g]) * n.z;
                    if (out_ > 0f) { sx -= n.x * out_; sy -= n.y * out_; sz -= n.z * out_; }
                }
                _dx[g] = sx; _dy[g] = sy; _dz[g] = sz;
            }
        }

        /// <summary>Cosine to the skin's outward normal above which a way out counts as "out in front of the collider".</summary>
        public const float OutwardExit = 0.3f;

        /// <summary>Colliders up to this thick (10 mm radius: fingers and palm) can slip through the skin between its points; only
        /// for them the skin is held behind (thicker ones the skin cannot jump over).</summary>
        public const float Thin = 0.1f;

        /// <summary>Dev switch: hold skin behind thin colliders (see <see cref="Thin"/>).</summary>
        public static bool HoldThin = true;

        /// <summary>Colliders up to this thick (30 mm radius: arms, hands, fingers) never push the skin out past its rest
        /// point (see Collide): the breast does not wrap round an arm pressed in far. Where the skin cannot get behind
        /// an upper arm pressed deep into the breast's side, it is left inside the arm (hidden by it) rather than
        /// wrapped round it in front.</summary>
        public const float Limb = 0.3f;

        /// <summary>Dev switch: never push skin out past its rest point (see Collide).</summary>
        public static bool HoldAll = true;

        /// <summary>Skin this close to a collider's surface (0.5 mm) counts as pressed by it.</summary>
        public const float Touch = 0.005f;

        /// <summary>Skin inside a collider goes to its nearest surface (from where it lies now), at most Max depth from
        /// its rest point. Colliders press from outside: where the nearest way out leads out in front of the collider
        /// (the skin got past its middle, a thin finger moving further in a step than it is thick), the skin goes out
        /// behind it instead, against its normal, so the collider never ends up inside the breast.</summary>
        private bool Collide(Shape[] cur, Box3[] curBox, float skin, float maxDepth)
        {
            bool any = false;
            int ns = cur.Length;
            for (int ai = 0, g = _actN > 0 ? _act[0] : 0; ai < _actN; g = ++ai < _actN ? _act[ai] : 0)
            {
                if (_mask[g] <= 0f) continue;
                var x = new Vector3(_p[g].x + _dx[g], _p[g].y + _dy[g], _p[g].z + _dz[g]);
                float sk = ExtraGap != null && g < ExtraGap.Length ? skin + ExtraGap[g] : skin;
                bool hit = false, thinHit = false;
                int c0 = _cStart[g], cn = _cEnd[g] - c0;
                for (int pass = 0; pass < 2; pass++)
                {
                    bool movedNow = false;
                    // Only the shapes near where the point lay when the round began (see Candidates); all of them once it
                    // has moved farther than the slack.
                    bool list = Within(x, g);
                    int count = list ? cn : ns;
                    for (int q = 0; q < count; q++)
                    {
                        int s = list ? _cIdx[c0 + q] : q;
                        ref var b = ref curBox[s];
                        if (x.x < b.Min.x || x.x > b.Max.x || x.y < b.Min.y || x.y > b.Max.y || x.z < b.Min.z || x.z > b.Max.z) continue;
                        PushTotal++;
                        if (!cur[s].Push(x, sk, out var t)) continue;
                        var way = t - x; float wl = way.magnitude;
                        bool thin = HoldThin && cur[s].Thickness <= Thin;
                        if (thin && wl > 1e-6f && Vector3.Dot(way, _gn[g]) > OutwardExit * wl) t = Behind(cur[s], x, _gn[g], sk, ref b);
                        // Any collider: pushing the skin out past where it rests means the collider is in the breast
                        // already (pressed in far, or come in through it); the skin belongs behind it.
                        else if (HoldAll && cur[s].Thickness <= Limb && Vector3.Dot(t - _p[g], _gn[g]) > Touch) t = Behind(cur[s], x, _gn[g], sk, ref b);
                        if (thin) thinHit = true;
                        if (_record && pass == 0 && _rawShape[g] < 0) { _rawShape[g] = _nearIdx[s]; _rawPush[g] = t - _p[g]; }
                        if ((t - x).sqrMagnitude > 1e-12f)
                        {
                            x = t; movedNow = true;
                            if (list && !Within(x, g)) { list = false; count = ns; q = s; } // the rest: every shape after s
                        }
                        hit = true;
                    }
                    if (!movedNow) break;
                }
                if (!hit)
                {
                    // Resting on a collider's surface (pushed there before) still counts as pressed.
                    bool touch = false;
                    bool tl = Within(x, g);
                    int tc = tl ? cn : ns;
                    for (int q = 0; q < tc && !touch; q++)
                    {
                        int s = tl ? _cIdx[c0 + q] : q;
                        if (cur[s].Thickness > Thin) continue;
                        ref var b = ref curBox[s];
                        if (x.x < b.Min.x - Touch || x.x > b.Max.x + Touch || x.y < b.Min.y - Touch || x.y > b.Max.y + Touch || x.z < b.Min.z - Touch || x.z > b.Max.z + Touch) continue;
                        touch = cur[s].Push(x, sk + Touch, out _);
                    }
                    _held[g] = touch;
                    continue;
                }
                _held[g] = thinHit;
                any = true;
                var d = x - _p[g];
                float m = d.magnitude;
                if (m > maxDepth) d *= maxDepth / m;
                _dx[g] = d.x; _dy[g] = d.y; _dz[g] = d.z;
            }
            return any;
        }

        /// <summary>How far a point may move from where it lay when the candidates were taken (10 mm) and still meet
        /// only those shapes.</summary>
        private const float Slack = 0.05f;
        /// <summary>Test only the shapes near each point (see <see cref="Candidates"/>); off: every shape (same result, slower).</summary>
        public bool NearShapesOnly = true;
        private int[] _cStart = new int[1];
        private int[] _cEnd = new int[0];
        private int[] _cIdx = new int[64];
        private Vector3[] _cAt = new Vector3[0];

        /// <summary>Per group, the shapes whose box (grown by <see cref="Slack"/> and <see cref="Touch"/>) holds the point as it
        /// lies now, in shape order: Collide tests only those while the point stays within the slack, the same tests in
        /// the same order as testing every shape.</summary>
        private void Candidates(Box3[] curBox)
        {
            if (_cStart.Length < _gc + 1) _cStart = new int[_gc + 1];
            if (_cEnd.Length < _gc) _cEnd = new int[_gc];
            if (_cAt.Length < _gc) _cAt = new Vector3[_gc];
            int n = 0, ns = curBox.Length;
            float m = Slack + Touch;
            for (int ai = 0, g = _actN > 0 ? _act[0] : 0; ai < _actN; g = ++ai < _actN ? _act[ai] : 0)
            {
                _cStart[g] = n; _cEnd[g] = n;
                if (_mask[g] <= 0f) continue;
                var x = new Vector3(_p[g].x + _dx[g], _p[g].y + _dy[g], _p[g].z + _dz[g]);
                _cAt[g] = x;
                for (int s = 0; s < ns; s++)
                {
                    ref var b = ref curBox[s];
                    if (x.x < b.Min.x - m || x.x > b.Max.x + m || x.y < b.Min.y - m || x.y > b.Max.y + m || x.z < b.Min.z - m || x.z > b.Max.z + m) continue;
                    if (n == _cIdx.Length) System.Array.Resize(ref _cIdx, n * 2);
                    _cIdx[n++] = s;
                }
                _cEnd[g] = n;
            }
            CandTotal += n;
        }

        private bool Within(Vector3 x, int g)
        {
            if (!NearShapesOnly) return false;
            var a = _cAt[g];
            return Mathf.Abs(x.x - a.x) <= Slack && Mathf.Abs(x.y - a.y) <= Slack && Mathf.Abs(x.z - a.z) <= Slack;
        }

        /// <summary>No edge longer than <see cref="MaxStretch"/> times its rest length: both ends drawn together.</summary>
        private void LimitStretch()
        {
            for (int ei = 0; ei < _edgeActN; ei++)
            {
                int k = _edgeAct[ei];
                int a = _ea[k], b = _eb[k];
                float l0 = _el[k];
                if (l0 <= 0f) continue;
                float ax = _p[a].x + _dx[a], ay = _p[a].y + _dy[a], az = _p[a].z + _dz[a];
                float bx = _p[b].x + _dx[b], by = _p[b].y + _dy[b], bz = _p[b].z + _dz[b];
                float ex = bx - ax, ey = by - ay, ez = bz - az;
                float l = Mathf.Sqrt(ex * ex + ey * ey + ez * ez);
                float max = MaxStretch * l0;
                if (l <= max) continue;
                float wa = _mask[a] > 0f && _isAct[a] ? 1f : 0f, wb = _mask[b] > 0f && _isAct[b] ? 1f : 0f;
                if (wa + wb == 0f) continue;
                float c = (l - max) / l / (wa + wb);
                _dx[a] += ex * c * wa; _dy[a] += ey * c * wa; _dz[a] += ez * c * wa;
                _dx[b] -= ex * c * wb; _dy[b] -= ey * c * wb; _dz[b] -= ez * c * wb;
            }
        }

        /// <summary>Cotangent weights and the screening term from the first frame's positions (as the old solver), and
        /// the edge list.</summary>
        private void Measure()
        {
            var nbStart = _t.NbStart; var nbIdx = _t.NbIdx; var tri = _t.Triangles;
            var cot = new float[nbIdx.Length];
            var area = new float[_gc];
            int Slot(int a, int b) { for (int k = nbStart[a]; k < nbStart[a + 1]; k++) if (nbIdx[k] == b) return k; return -1; }
            void AddCot(int a, int b, float w) { int k = Slot(a, b); if (k >= 0) cot[k] += w; k = Slot(b, a); if (k >= 0) cot[k] += w; }
            for (int q = 0; q + 2 < tri.Length; q += 3)
            {
                int a = tri[q], b = tri[q + 1], c = tri[q + 2];
                if (a == b || b == c || a == c) continue;
                Vector3 pa = _p[a], pb = _p[b], pc = _p[c];
                float twice = Vector3.Cross(pb - pa, pc - pa).magnitude;
                if (twice < 1e-10f) continue;
                area[a] += twice / 6f; area[b] += twice / 6f; area[c] += twice / 6f;
                AddCot(b, c, 0.5f * Vector3.Dot(pb - pa, pc - pa) / twice);
                AddCot(c, a, 0.5f * Vector3.Dot(pc - pb, pa - pb) / twice);
                AddCot(a, b, 0.5f * Vector3.Dot(pa - pc, pb - pc) / twice);
            }
            var ea = new List<int>(); var eb = new List<int>();
            for (int a = 0; a < _gc; a++)
            {
                float wsum = 0f; int c = 0;
                for (int k = nbStart[a]; k < nbStart[a + 1]; k++)
                {
                    if (cot[k] < 0f) cot[k] = 0f;
                    wsum += cot[k]; c++;
                    if (nbIdx[k] > a) { ea.Add(a); eb.Add(nbIdx[k]); }
                }
                if (wsum > 1e-8f && area[a] > 0f)
                {
                    for (int k = nbStart[a]; k < nbStart[a + 1]; k++) _nbW[k] = cot[k] / wsum;
                    _edge2[a] = 4f * area[a] / wsum;
                }
                else
                {
                    float e2 = 0f;
                    for (int k = nbStart[a]; k < nbStart[a + 1]; k++)
                    {
                        _nbW[k] = c > 0 ? 1f / c : 0f;
                        float l = (_p[nbIdx[k]] - _p[a]).magnitude; e2 += _nbW[k] * l * l;
                    }
                    _edge2[a] = e2;
                }
            }
            _ea = ea.ToArray(); _eb = eb.ToArray(); _el = new float[_ea.Length];
            _measured = true;
        }

        private sealed class Shifted : Shape
        {
            private Shape _in = null!;
            private Vector3 _off;
            private Box3 _b;
            public void Set(Shape s, Vector3 off) { _in = s; _off = off; SourceId = s.SourceId; Part = s.Part; var b = s.Bounds; _b = new Box3(b.Min + off, b.Max + off); }
            public override Box3 Bounds => _b;
            public override float Thickness => _in.Thickness;
            public override bool RaysFromOutside => _in.RaysFromOutside;
            public override bool Push(Vector3 p, float skin, out Vector3 target)
            {
                bool r = _in.Push(p - _off, skin, out target);
                target += _off;
                return r;
            }
            public override Vector3 PushAlong(Vector3 p, Vector3 dir, float skin) => _in.PushAlong(p - _off, dir, skin) + _off;
        }
    }
}
