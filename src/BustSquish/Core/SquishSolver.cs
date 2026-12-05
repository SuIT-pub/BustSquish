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
        private readonly float[] _avgEdge, _edge2, _decay; // per group (_edge2: weighted mean squared edge length)
        private int[] _hopCount = new int[0];
        private Vector3[] _contact = new Vector3[0]; // per group: the contact push it must at least get (pinned groups)
        private bool[] _hidden = new bool[0];        // per group: pushed deeper than MaxDepth (faded): stays as it is
        private float _deepest;                      // longest contact push this frame: nothing sinks deeper
        private const float Omega = 1.45f;           // over-relaxation (measured best for the obstacle form)
        private const int ColdSweeps = 24;           // sweep pairs on a cold start (first contact); warm frames use 2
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

        /// <summary>Per group: how the collider presses this skin (zero without contact), before the Max-depth limits: to
        /// its nearest surface, the way a collider pushes on what it touches (the dent can carry the skin another way, along
        /// its contact patch: that is friction, not force); the way the skin went where the collider has passed it (its
        /// nearest surface then lies in front of the skin). The give-way force and the grip read this. Valid after Solve.</summary>
        public Vector3[] RawPush => _force;
        private Vector3[] _force = new Vector3[0];
        /// <summary>Per group: index into the shapes passed to Solve of the shape that gave <see cref="RawPush"/>, −1 without contact.</summary>
        public int[] RawShape => _rawShape;
        private Vector3[] _raw = new Vector3[0];
        private int[] _rawShape = new int[0];
        private readonly List<int> _nearIdx = new List<int>();
        /// <summary>Dev switch (A/B): keep the skin on the body side of a collider that passed it.</summary>
        public static bool KeepSide = true;
        private Vector3[] _prevRaw = new Vector3[0];
        // Per group: the Key of the collider that pushed it this / last frame (int.MinValue: none). Keyed, not by its
        // index in the shapes: shapes coming and going (a thigh collider entering the gathered area) shifted the
        // indices, and held skin let go of the collider holding it.
        private int[] _prevKey = new int[0], _rawKey = new int[0];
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
        private float[] _ringW = new float[0];  // per group: bulge ring weight (sine across the ring), 0 outside it
        private float[] _dist = new float[0];   // per group: distance along the skin from the nearest contact
        private const int MaxHops = 400;
        private const float MaxBulgeSlope = 0.25f; // the bulge ring's peak, as a share of its width        // safety cap of the zone in mesh edges (its reach is a distance)
        private const float SmoothRadius = 0.12f; // 12 mm: the skin normal a held contact is pushed along is averaged over this
        private int[] _smStart = new int[0], _smIdx = new int[0]; // per group: the groups within SmoothRadius (CSR)
        private float[] _smW = new float[0];     // and their weights (area; a sample stands for the area of its share)
        private const int SmoothSamples = 32;    // at most this many per group (the nipple is meshed 10–20× finer)
        private Vector3[] _ns = new Vector3[0];  // per group: smoothed normal (valid where _nsFrame == _frame)
        private int[] _nsFrame = new int[0];
        private int _frame;
        /// <summary>Per group: which breast it belongs to (0/1). Optional; a collider's contact patch is taken per side.</summary>
        public byte[]? GroupSide;
        private const int MaxPatches = 32;
        private readonly int[] _patchKey = new int[MaxPatches]; // the collider's Key
        private readonly byte[] _patchSide = new byte[MaxPatches];
        private readonly Vector3[] _patchDir = new Vector3[MaxPatches];
        private readonly float[] _patchIn = new float[MaxPatches];
        private readonly int[] _prevPatchKey = new int[MaxPatches];
        private readonly byte[] _prevPatchSide = new byte[MaxPatches];
        private readonly Vector3[] _prevPatchDir = new Vector3[MaxPatches];
        private int _prevPatchCount;
        private int _patchCount;
        /// <summary>A collider first seen deep in the breast (a pose loaded with an arm already in it) is moved in from
        /// where it would just touch the skin, this far per frame (2 mm): the skin gets pressed in the way it would have
        /// been, with a history, instead of each point taking its own nearest way out.</summary>
        public const float EaseStep = 0.02f;
        private readonly Dictionary<int, Vector3> _ease = new Dictionary<int, Vector3>(); // per collider key: shift left
        private HashSet<int> _touching = new HashSet<int>(), _wasTouching = new HashSet<int>();
        private readonly HashSet<int> _present = new HashSet<int>();
        private readonly List<int> _easeDrop = new List<int>();
        private readonly List<Shifted> _shifted = new List<Shifted>();
        private int _shiftedUsed;
        private readonly List<int> _fresh = new List<int>();
        private readonly Dictionary<int, Vector3> _pressDir = new Dictionary<int, Vector3>(); // per collider key: the way it was eased in
        private int[] _freshRoot = new int[16];
        private readonly HashSet<int> _jumped = new HashSet<int>();
        private int _quiet;
        private int _transition = -1;          // frames since a jump started a pose change; -1: none
        private const float MinJump = 0.2f;    // 20 mm in one frame
        private const float MinMove = 0.05f;   // 5 mm in one frame: still on its way during a pose change
        private const int QuietFrames = 3;
        private const int MaxTransition = 45;  // frames: an animation moving that fast keeps its contacts after that
        /// <summary>True while colliders that jumped are left out (waiting for the pose to settle).</summary>
        public bool Settling => _jumped.Count > 0;
        private Dictionary<int, Vector3> _lastCenter = new Dictionary<int, Vector3>(), _center = new Dictionary<int, Vector3>(); // per collider key
        /// <summary>Dev: the last colliders that started easing in (frame, key, how far back, whether they jumped).</summary>
        public readonly List<string> EaseLog = new List<string>();
        /// <summary>True while a collider is still being moved in (the result changes every frame though nothing moved).</summary>
        public bool EasingIn => _ease.Count > 0 || _jumped.Count > 0;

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
            _raw = new Vector3[g]; _rawShape = new int[g]; _prevRaw = new Vector3[g]; _prevKey = new int[g]; _rawKey = new int[g]; _n0 = new Vector3[g]; _contact = new Vector3[g]; _hidden = new bool[g];
            _ns = new Vector3[g]; _nsFrame = new int[g]; _force = new Vector3[g];
            for (int i = 0; i < g; i++) { _rawShape[i] = -1; _rawKey[i] = _prevKey[i] = int.MinValue; }
            _hops = new int[g]; _ringW = new float[g]; _dist = new float[g];
            _active = new int[g];
            _avgEdge = new float[g]; // measured from world positions on the first Solve
            _edge2 = new float[g];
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

        /// <summary>Edge lengths and the spread's weights, from the first frame's positions. The weights are the cotangent
        /// Laplacian (an area-weighted neighbour mean is one only on a uniform mesh: where the fine nipple mesh meets the
        /// coarser breast, it let the coarse skin hold the fine one and the dent could not get out). The screening term
        /// per group is its own area: u = Σw·u_k / (Σw + A/λ²), stored as normalised weights and
        /// <see cref="_edge2"/> = 4A/Σw, so that the decay 1/(1 + edge2/(4λ²)) is exactly that.</summary>
        private void MeasureEdges()
        {
            var nbStart = _t.NbStart; var nbIdx = _t.NbIdx; var tri = _t.Triangles;
            var cot = new float[nbIdx.Length];
            var area = new float[_gc];
            int Slot(int a, int b)
            {
                for (int k = nbStart[a]; k < nbStart[a + 1]; k++) if (nbIdx[k] == b) return k;
                return -1;
            }
            void AddCot(int a, int b, float w)
            {
                int k = Slot(a, b); if (k >= 0) cot[k] += w;
                k = Slot(b, a); if (k >= 0) cot[k] += w;
            }
            for (int q = 0; q + 2 < tri.Length; q += 3)
            {
                int a = tri[q], b = tri[q + 1], c = tri[q + 2];
                if (a == b || b == c || a == c) continue;
                Vector3 pa = _pos[a], pb = _pos[b], pc = _pos[c];
                float twice = Vector3.Cross(pb - pa, pc - pa).magnitude;
                if (twice < 1e-10f) continue;
                area[a] += twice / 6f; area[b] += twice / 6f; area[c] += twice / 6f;
                // ½·cot of the angle opposite each edge.
                AddCot(b, c, 0.5f * Vector3.Dot(pb - pa, pc - pa) / twice);
                AddCot(c, a, 0.5f * Vector3.Dot(pc - pb, pa - pb) / twice);
                AddCot(a, b, 0.5f * Vector3.Dot(pa - pc, pb - pc) / twice);
            }
            double sum = 0; int n = 0;
            for (int a = 0; a < _gc; a++)
            {
                float s = 0f, wsum = 0f;
                int c = 0;
                for (int k = nbStart[a]; k < nbStart[a + 1]; k++)
                {
                    s += (_pos[nbIdx[k]] - _pos[a]).magnitude; c++;
                    if (cot[k] < 0f) cot[k] = 0f; // obtuse pairs: keep the scheme monotone (no overshoot)
                    wsum += cot[k];
                }
                if (wsum > 1e-8f && area[a] > 0f)
                {
                    for (int k = nbStart[a]; k < nbStart[a + 1]; k++) _nbW[k] = cot[k] / wsum;
                    _edge2[a] = 4f * area[a] / wsum;
                }
                else
                {
                    // Degenerate surroundings: plain mean, decay from the mean squared edge.
                    float e2 = 0f;
                    for (int k = nbStart[a]; k < nbStart[a + 1]; k++)
                    {
                        _nbW[k] = c > 0 ? 1f / c : 0f;
                        float l = (_pos[nbIdx[k]] - _pos[a]).magnitude; e2 += _nbW[k] * l * l;
                    }
                    _edge2[a] = e2;
                }
                _avgEdge[a] = c > 0 ? s / c : 0f;
                sum += s; n += c;
            }
            _meanEdge = n > 0 ? (float)(sum / n) : 0.01f;
            _edgesMeasured = true;
            _decayRadius = -1f; // decay depends on _edge2
            BuildSmoothing();
        }

        /// <summary>Per group, the groups within <see cref="SmoothRadius"/> along the skin (first frame's positions), at
        /// most <see cref="SmoothSamples"/>: spread evenly over them by distance, each weighted with the area of the
        /// share it stands for.</summary>
        private void BuildSmoothing()
        {
            var start = new int[_gc + 1];
            var idx = new List<int>(_gc * 16);
            var w = new List<float>(_gc * 16);
            var seeds = new bool[_gc];
            var hops = new int[_gc];
            var dist = new float[_gc];
            var area = _t.Area;
            for (int g = 0; g < _gc; g++)
            {
                start[g] = idx.Count;
                if (_mask[g] <= 0f) { idx.Add(g); w.Add(1f); continue; }
                seeds[g] = true;
                _t.HopDistance(seeds, MaxHops, hops, _pos, SmoothRadius, dist);
                seeds[g] = false;
                int n = _t.ReachedCount, k = n < SmoothSamples ? n : SmoothSamples;
                for (int j = 0; j < k; j++)
                {
                    int from = j * n / k, to = (j + 1) * n / k;
                    float a = 0f;
                    for (int q = from; q < to; q++) a += area[_t.Reached[q]];
                    idx.Add(_t.Reached[from]); w.Add(a);
                }
            }
            start[_gc] = idx.Count;
            _smStart = start; _smIdx = idx.ToArray(); _smW = w.ToArray();
        }

        // Per group, the near shapes whose bounds hold its rest point, in shape order (CSR): the contact passes test only
        // those (with 80 colliders near, a hand's capsules, testing every shape for every group took most of the frame).
        private int[] _candStart = new int[1], _candIdx = new int[64], _cellStart = new int[1], _cellIdx = new int[0];
        private int[] _pairG = new int[64], _pairS = new int[64];
        // The same grid the other way round: per cell, the near shapes whose bounds reach into it, in shape order (for
        // points the dent moved, which are not where the candidates were found).
        private int[] _shapeCellStart = new int[1], _shapeCellIdx = new int[64];
        private Vector3 _gridMin;
        private float _gridH = 1f;
        private int _gridNx, _gridNy, _gridNz;
        private readonly Dictionary<int, int> _keyIdx = new Dictionary<int, int>();

        private void BuildCandidates()
        {
            int gc = _gc, ns = _near.Count;
            if (_candStart.Length < gc + 1) _candStart = new int[gc + 1];
            System.Array.Clear(_candStart, 0, gc + 1);
            _keyIdx.Clear();
            for (int s = 0; s < ns; s++) _keyIdx[_nearKey[s]] = s;
            if (ns == 0) return;
            // A grid over the near shapes' union, the groups in it binned by cell.
            var u = _nearUnion;
            var ext = u.Max - u.Min;
            float h = Mathf.Max(Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z)) / 12f, 0.05f);
            int nx = Mathf.Max(1, Mathf.CeilToInt(ext.x / h)), ny = Mathf.Max(1, Mathf.CeilToInt(ext.y / h)), nz = Mathf.Max(1, Mathf.CeilToInt(ext.z / h));
            int ncell = nx * ny * nz;
            _gridMin = u.Min; _gridH = h; _gridNx = nx; _gridNy = ny; _gridNz = nz;
            if (_cellStart.Length < ncell + 1) _cellStart = new int[ncell + 1];
            System.Array.Clear(_cellStart, 0, ncell + 1);
            if (_cellIdx.Length < gc) _cellIdx = new int[gc];
            int Cell(int ix, int iy, int iz) => (iz * ny + iy) * nx + ix;
            int Ix(float v, float min, int n) { int i = (int)((v - min) / h); return i < 0 ? 0 : i >= n ? n - 1 : i; }
            bool In(Vector3 pt, ref Box3 b) => !(pt.x < b.Min.x || pt.x > b.Max.x || pt.y < b.Min.y || pt.y > b.Max.y || pt.z < b.Min.z || pt.z > b.Max.z);
            for (int g = 0; g < gc; g++)
            {
                if (_mask[g] <= 0f || !In(_pos[g], ref u)) continue;
                var pt = _pos[g];
                _cellStart[Cell(Ix(pt.x, u.Min.x, nx), Ix(pt.y, u.Min.y, ny), Ix(pt.z, u.Min.z, nz)) + 1]++;
            }
            for (int c = 0; c < ncell; c++) _cellStart[c + 1] += _cellStart[c];
            for (int g = 0; g < gc; g++)
            {
                if (_mask[g] <= 0f || !In(_pos[g], ref u)) continue;
                var pt = _pos[g];
                int c = Cell(Ix(pt.x, u.Min.x, nx), Ix(pt.y, u.Min.y, ny), Ix(pt.z, u.Min.z, nz));
                _cellIdx[_cellStart[c]++] = g;
            }
            for (int c = ncell; c > 0; c--) _cellStart[c] = _cellStart[c - 1];
            _cellStart[0] = 0;
            // Every (group, shape) whose bounds hold the group, shapes in order; then sorted by group (stable). On the
            // way, every (cell, shape) whose bounds reach into the cell.
            if (_shapeCellStart.Length < ncell + 1) _shapeCellStart = new int[ncell + 1];
            System.Array.Clear(_shapeCellStart, 0, ncell + 1);
            int np = 0, nsc = 0;
            for (int s = 0; s < ns; s++)
            {
                ref var b = ref _nearBounds[s];
                int x0 = Ix(b.Min.x, u.Min.x, nx), x1 = Ix(b.Max.x, u.Min.x, nx);
                int y0 = Ix(b.Min.y, u.Min.y, ny), y1 = Ix(b.Max.y, u.Min.y, ny);
                int z0 = Ix(b.Min.z, u.Min.z, nz), z1 = Ix(b.Max.z, u.Min.z, nz);
                for (int iz = z0; iz <= z1; iz++)
                    for (int iy = y0; iy <= y1; iy++)
                        for (int ix = x0; ix <= x1; ix++)
                        {
                            int c = Cell(ix, iy, iz);
                            _shapeCellStart[c + 1]++; nsc++;
                            for (int k = _cellStart[c], ke = _cellStart[c + 1]; k < ke; k++)
                            {
                                int g = _cellIdx[k];
                                if (!In(_pos[g], ref b)) continue;
                                if (np == _pairG.Length) { System.Array.Resize(ref _pairG, np * 2); System.Array.Resize(ref _pairS, np * 2); }
                                _pairG[np] = g; _pairS[np] = s; np++;
                            }
                        }
            }
            for (int i = 0; i < np; i++) _candStart[_pairG[i] + 1]++;
            for (int g = 0; g < gc; g++) _candStart[g + 1] += _candStart[g];
            if (_candIdx.Length < np) _candIdx = new int[np * 2];
            for (int i = 0; i < np; i++) _candIdx[_candStart[_pairG[i]]++] = _pairS[i];
            for (int g = gc; g > 0; g--) _candStart[g] = _candStart[g - 1];
            _candStart[0] = 0;
            for (int c = 0; c < ncell; c++) _shapeCellStart[c + 1] += _shapeCellStart[c];
            if (_shapeCellIdx.Length < nsc) _shapeCellIdx = new int[nsc * 2];
            for (int s = 0; s < ns; s++)
            {
                ref var b = ref _nearBounds[s];
                int x0 = Ix(b.Min.x, u.Min.x, nx), x1 = Ix(b.Max.x, u.Min.x, nx);
                int y0 = Ix(b.Min.y, u.Min.y, ny), y1 = Ix(b.Max.y, u.Min.y, ny);
                int z0 = Ix(b.Min.z, u.Min.z, nz), z1 = Ix(b.Max.z, u.Min.z, nz);
                for (int iz = z0; iz <= z1; iz++)
                    for (int iy = y0; iy <= y1; iy++)
                        for (int ix = x0; ix <= x1; ix++) { int c = Cell(ix, iy, iz); _shapeCellIdx[_shapeCellStart[c]++] = s; }
            }
            for (int c = ncell; c > 0; c--) _shapeCellStart[c] = _shapeCellStart[c - 1];
            _shapeCellStart[0] = 0;
        }

        /// <summary>Per collider and breast, the way it presses its contact patch on balance: the area-weighted sum of the
        /// pushes of the skin inside it this frame. Zero where it pushes the patch outward on the
        /// whole (a collider inside the body). Must run before the contacts (it reads last frame's pushes).</summary>
        private void MeasurePatches(float skin)
        {
            System.Array.Copy(_patchKey, _prevPatchKey, _patchCount);
            System.Array.Copy(_patchSide, _prevPatchSide, _patchCount); System.Array.Copy(_patchDir, _prevPatchDir, _patchCount);
            _prevPatchCount = _patchCount;
            _patchCount = 0;
            _touching.Clear();
            var area = _t.Area;
            for (int g = 0; g < _gc; g++)
            {
                if (_mask[g] <= 0f) continue;
                var pt = _pos[g];
                for (int c = _candStart[g], ce = _candStart[g + 1]; c < ce; c++)
                {
                    int s = _candIdx[c];
                    if (!_near[s].Push(pt, skin, out var t)) continue;
                    _touching.Add(Key(s));
                    int key = Key(s);
                    byte side = GroupSide != null ? GroupSide[g] : (byte)0;
                    int k = 0;
                    while (k < _patchCount && (_patchKey[k] != key || _patchSide[k] != side)) k++;
                    if (k == _patchCount)
                    {
                        if (k == MaxPatches) continue;
                        _patchKey[k] = key; _patchSide[k] = side; _patchDir[k] = Vector3.zero; _patchIn[k] = 0f; _patchCount++;
                    }
                    // The way the collider presses this skin: skin it already held with the push it got (a collider
                    // pressed deeper than its radius has its nearest surface in front of much of the skin, so that
                    // keeps the patch's way), new skin with its nearest surface. Summed, that is the way the collider
                    // presses the patch on balance. (_raw still holds last frame's pushes here.)
                    bool held = _rawKey[g] == key && _raw[g] != Vector3.zero;
                    var push = held ? _raw[g] : t - pt;
                    if (held)
                    {
                        // Held skin keeps voting for the way the patch went (friction holds it): its own push leans
                        // towards its normal where it faces away, and fed back frame after frame the patch's way
                        // turned on (1° a frame) for a collider standing still, until it pushed across its neighbour's.
                        int q = 0;
                        while (q < _prevPatchCount && (_prevPatchKey[q] != key || _prevPatchSide[q] != side)) q++;
                        if (q < _prevPatchCount && _prevPatchDir[q] != Vector3.zero) push = _prevPatchDir[q] * push.magnitude;
                    }
                    _patchDir[k] += push * area[g];
                    _patchIn[k] -= Vector3.Dot(push, SmoothNormal(g)) * area[g];
                }
            }
            // Only a patch the collider presses into the body counts (not one pushing skin outward, from inside).
            for (int k = 0; k < _patchCount; k++) _patchDir[k] = _patchIn[k] > 0f ? _patchDir[k].normalized : Vector3.zero;
            // A collider eased in presses the way it came, for as long as it stays in the skin (measured from the pushes
            // instead, which follow the patch and the skin's normal, the way turned on every frame towards the normal).
            if (_pressDir.Count > 0)
                for (int k = 0; k < _patchCount; k++)
                    if (_pressDir.TryGetValue(_patchKey[k], out var d)) _patchDir[k] = d;
        }

        /// <summary>Which collider near shape <paramref name="s"/> stands for, from frame to frame.</summary>
        private int Key(int s) => _nearKey[s];
        private readonly List<int> _nearKey = new List<int>();
        private readonly Dictionary<int, int> _srcCount = new Dictionary<int, int>();
        private readonly HashSet<int> _keysUsed = new HashSet<int>();

        /// <summary>Moves the colliders still easing in (<see cref="StartEase"/>) by what is left of their shift, one step
        /// less each frame; forgets those no longer near. Recomputes the near shapes' union.</summary>
        private void ApplyEase(SquishParams p, bool first)
        {
            if (first)
            {
                // Where each collider is this frame (before any shift), to tell a jump (a pose loaded) from a move.
                var swap = _lastCenter; _lastCenter = _center; _center = swap;
                _center.Clear();
                for (int s = 0; s < _near.Count; s++) { var b = _near[s].Bounds; _center[Key(s)] = 0.5f * (b.Min + b.Max); }
                // A collider that jumped (moved further than it is thick, and at least MinJump, since last frame) starts
                // a pose change: Studio moves the arms to a loaded pose over some frames, fast at first, then slower.
                // Every collider still on its way (moving more than MinMove a frame) is left out until none of them
                // has moved for QuietFrames frames; then they all come back at once, new to the skin, and ease in
                // together as on a fresh load. Eased in piece by piece, each part took its own way and the skin tore
                // between them; left in while it slowed down, a forearm swept through the breast and tore it open.
                bool jump = false, moving = false;
                for (int s = 0; s < _near.Count; s++)
                {
                    int key = Key(s);
                    if (!_lastCenter.TryGetValue(key, out var was) || !_center.TryGetValue(key, out var now)) continue;
                    float d = (now - was).magnitude;
                    if (d <= MinMove) continue;
                    bool jumped = d > Mathf.Max(_near[s].Thickness, MinJump);
                    if (!jumped && _transition < 0) continue;
                    jump |= jumped; moving = true;
                    if (_jumped.Add(key)) { _ease.Remove(key); _pressDir.Remove(key); }
                }
                if (jump && _transition < 0) _transition = 0;
                if (_transition >= 0)
                {
                    _transition++;
                    _quiet = moving ? 0 : _quiet + 1;
                    if (_quiet >= QuietFrames || _transition > MaxTransition) { _jumped.Clear(); _transition = -1; }
                    else
                    {
                        int w = 0;
                        for (int s = 0; s < _near.Count; s++)
                        {
                            if (_jumped.Contains(_nearKey[s])) continue;
                            _near[w] = _near[s]; _nearIdx[w] = _nearIdx[s]; _nearKey[w] = _nearKey[s]; _nearBounds[w] = _nearBounds[s]; w++;
                        }
                        _near.RemoveRange(w, _near.Count - w); _nearIdx.RemoveRange(w, _nearIdx.Count - w); _nearKey.RemoveRange(w, _nearKey.Count - w);
                    }
                }
            }
            if (_ease.Count > 0)
            {
                _present.Clear();
                for (int s = 0; s < _near.Count; s++)
                {
                    int key = Key(s);
                    _present.Add(key);
                    if (_near[s] is Shifted || !_ease.TryGetValue(key, out var off)) continue;
                    float len = off.magnitude;
                    off = len > EaseStep ? off * ((len - EaseStep) / len) : Vector3.zero;
                    if (off == Vector3.zero) { _ease.Remove(key); continue; }
                    _ease[key] = off;
                    if (_shiftedUsed == _shifted.Count) _shifted.Add(new Shifted());
                    var sh = _shifted[_shiftedUsed++];
                    sh.Set(_near[s], off);
                    _near[s] = sh;
                    _nearBounds[s] = sh.Bounds.Expanded(p.Skin);
                }
                _easeDrop.Clear();
                foreach (var k in _ease.Keys) if (!_present.Contains(k)) _easeDrop.Add(k);
                foreach (var k in _easeDrop) _ease.Remove(k);
            }
            _nearUnion = Box3.Empty;
            for (int s = 0; s < _near.Count; s++) { _nearUnion.Encapsulate(_nearBounds[s].Min); _nearUnion.Encapsulate(_nearBounds[s].Max); }
        }

        /// <summary>Colliders that touch the skin this frame and did not last frame, and lie deeper in it than half their
        /// radius (a pose loaded with the arms already deep in the breasts; from about their radius on, the nearest way
        /// out of a collider leads around it), are moved back out to where they just touch it and
        /// from there in by <see cref="EaseStep"/> per frame: the skin is pressed in the way it would have been, with a
        /// history (else the skin in front of an arm took its nearest way out in front of it, the skin around it behind
        /// it, and the sheet tore between). Colliders arriving together that overlap (upper arm, forearm and hand of one
        /// arm; crossed arms) move as one, along the outward normal of the skin they are in: each on its own way, the
        /// elbow came apart and the skin between was pushed two ways. Too deep to back out within twice Max depth:
        /// another body standing in this one, left as it is. Returns true if any collider starts easing in.</summary>
        private int[] _freshSides = new int[0];
        private readonly Dictionary<int, int> _easeSides = new Dictionary<int, int>(); // per collider key easing in: the breasts its group is in

        /// <summary>The breasts (bit per side) the fresh colliders of group <paramref name="root"/> are in.</summary>
        private int GroupSidesOf(int root, int n)
        {
            int sides = 0;
            for (int i = 0; i < n; i++)
            {
                int j = i; while (_freshRoot[j] != j) j = _freshRoot[j];
                if (j == root) sides |= _freshSides[i];
            }
            return sides;
        }

        private bool StartEase(SquishParams p)
        {
            _fresh.Clear();
            for (int s = 0; s < _near.Count; s++)
            {
                int key = Key(s);
                if (!_touching.Contains(key) || _ease.ContainsKey(key)) continue;
                if (!_wasTouching.Contains(key)) _fresh.Add(s); // new to the skin (or back after a jump)
            }
            if (_fresh.Count == 0) return false;
            int n = _fresh.Count;
            if (_freshRoot.Length < n) _freshRoot = new int[n * 2];
            for (int i = 0; i < n; i++) _freshRoot[i] = i;
            int Root(int i) { while (_freshRoot[i] != i) i = _freshRoot[i] = _freshRoot[_freshRoot[i]]; return i; }
            // Which breasts each one is in (bit per side): an arm reaching across the body, its upper arm deep in one
            // breast, its hand on the other, eased in as one along the upper arm's way, pushed the hand in sideways
            // across the other breast, and the skin under its fingers was carried along their length (30 mm for a
            // grip 8 mm deep) and tore. Overlapping colliders that share a breast move as one (one in a breast and
            // one in none join too); two in different breasts only, never.
            if (_freshSides.Length < n) _freshSides = new int[n * 2];
            for (int i = 0; i < n; i++)
            {
                int s = _fresh[i], sides = 0;
                var shape = _near[s]; var b = _nearBounds[s];
                for (int g = 0; g < _gc && sides != 3; g++)
                {
                    if (_mask[g] <= 0f || !b.Contains(_pos[g]) || !shape.Push(_pos[g], 0f, out _)) continue;
                    sides |= 1 << (GroupSide != null ? GroupSide[g] & 1 : 0);
                }
                _freshSides[i] = sides;
            }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (!_near[_fresh[i]].Bounds.Overlaps(_near[_fresh[j]].Bounds)) continue;
                    int ri = Root(i), rj = Root(j);
                    if (ri == rj) continue;
                    int si = GroupSidesOf(ri, n), sj = GroupSidesOf(rj, n);
                    if (si != 0 && sj != 0 && (si & sj) == 0) continue; // in different breasts only
                    _freshRoot[ri] = rj;
                }
            bool any = false;
            var area = _t.Area;
            for (int r = 0; r < n; r++)
            {
                if (Root(r) != r) continue;
                float ox = 0f, oy = 0f, oz = 0f;
                bool deep = false;
                for (int i = 0; i < n; i++)
                {
                    if (Root(i) != r) continue;
                    int s = _fresh[i];
                    var shape = _near[s]; var b = _nearBounds[s];
                    float half = 0.5f * shape.Thickness;
                    float deepest = 0f;
                    for (int g = 0; g < _gc; g++)
                    {
                        if (_mask[g] <= 0f) continue;
                        var pt = _pos[g];
                        if (!b.Contains(pt) || !shape.Push(pt, 0f, out var t)) continue;
                        float m = (t - pt).magnitude;
                        if (m > deepest) deepest = m;
                        var nn = SmoothNormal(g);
                        float w = m * area[g];
                        ox += nn.x * w; oy += nn.y * w; oz += nn.z * w;
                    }
                    if (deepest > EaseStep && deepest > half) deep = true;
                }
                if (!deep) continue;
                var dir = new Vector3(ox, oy, oz);
                // Touching a collider already easing in (a pose loads over a few frames, the arm arrives piece by
                // piece): the same way, the arm moves as one. Not one in the other breast only (crossed arms: the
                // other arm's way).
                int rSides = GroupSidesOf(r, n);
                if (_pressDir.Count > 0)
                    for (int i = 0; i < n; i++)
                    {
                        if (Root(i) != r) continue;
                        var bi = _near[_fresh[i]].Bounds;
                        for (int s2 = 0; s2 < _near.Count; s2++)
                        {
                            int k2 = Key(s2);
                            if (!_pressDir.TryGetValue(k2, out var pd2) || !_ease.ContainsKey(k2)) continue;
                            if (rSides != 0 && _easeSides.TryGetValue(k2, out int es) && es != 0 && (es & rSides) == 0) continue;
                            if ((_near[s2] is Shifted sh2 ? sh2.Inner : _near[s2]).Bounds.Overlaps(bi)) { dir = -pd2; break; }
                        }
                    }
                if (dir.sqrMagnitude < 1e-20f) continue;
                dir.Normalize();
                float hi = 2f * p.MaxDepth;
                if (Inside(r, n, dir * hi)) continue;
                float lo = 0f;
                for (int it = 0; it < 16; it++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (Inside(r, n, dir * mid)) lo = mid; else hi = mid;
                }
                // One step more: ApplyEase takes a step off before the first frame, so it starts just touching.
                var off = dir * (hi + EaseStep);
                for (int i = 0; i < n; i++) if (Root(i) == r) { _ease[Key(_fresh[i])] = off; _pressDir[Key(_fresh[i])] = -dir; _easeSides[Key(_fresh[i])] = rSides; }
                if (EaseLog.Count > 40) EaseLog.RemoveAt(0);
                int members = 0; for (int i = 0; i < n; i++) if (Root(i) == r) members++;
                EaseLog.Add($"f{_frame} {members} of {_near.Count} near: back {off.magnitude * 100f:F0} mm");
                any = true;
            }
            return any;
        }

        /// <summary>Whether any breast skin lies inside a collider of fresh group <paramref name="root"/> moved by
        /// <paramref name="off"/>.</summary>
        private bool Inside(int root, int n, Vector3 off)
        {
            for (int i = 0; i < n; i++)
            {
                int j = i; while (_freshRoot[j] != j) j = _freshRoot[j];
                if (j != root) continue;
                int s = _fresh[i];
                var shape = _near[s]; var b = _nearBounds[s];
                for (int g = 0; g < _gc; g++)
                {
                    if (_mask[g] <= 0f) continue;
                    var pt = _pos[g] - off;
                    if (b.Contains(pt) && shape.Push(pt, 0f, out _)) return true;
                }
            }
            return false;
        }

        /// <summary>A collider moved by a fixed offset.</summary>
        private sealed class Shifted : Shape
        {
            private Shape _in = null!;
            private Vector3 _off;
            private Box3 _b;
            public void Set(Shape s, Vector3 off)
            {
                _in = s; _off = off; SourceId = s.SourceId; Part = s.Part;
                var b = s.Bounds; _b = new Box3(b.Min + off, b.Max + off);
            }
            public override Box3 Bounds => _b;
            public Shape Inner => _in;
            public override float Thickness => _in.Thickness;
            public override bool RaysFromOutside => _in.RaysFromOutside;
            public override bool Push(Vector3 p, float skin, out Vector3 target)
            {
                bool r = _in.Push(p - _off, skin, out var t);
                target = t + _off;
                return r;
            }
            public override Vector3 PushAlong(Vector3 p, Vector3 dir, float skin) => _in.PushAlong(p - _off, dir, skin) + _off;
        }

        /// <param name="key">The collider's <see cref="Key"/>.</param>
        private Vector3 PatchDir(int key, int g)
        {
            byte side = GroupSide != null ? GroupSide[g] : (byte)0;
            for (int k = 0; k < _patchCount; k++)
                if (_patchKey[k] == key && _patchSide[k] == side) return _patchDir[k];
            return Vector3.zero;
        }

        /// <summary>The skin's outward normal at group <paramref name="g"/>, averaged (by area) over the skin within
        /// <see cref="SmoothRadius"/>: the direction the breast, not the nipple's side, faces there.</summary>
        private Vector3 SmoothNormal(int g)
        {
            if (_nsFrame[g] == _frame) return _ns[g];
            float x = 0f, y = 0f, z = 0f;
            for (int k = _smStart[g]; k < _smStart[g + 1]; k++)
            {
                int q = _smIdx[k];
                var n = _n0[q]; float a = _smW[k];
                x += n.x * a; y += n.y * a; z += n.z * a;
            }
            float len = Mathf.Sqrt(x * x + y * y + z * z);
            var r = len > 1e-12f ? new Vector3(x / len, y / len, z / len) : _n0[g];
            _ns[g] = r; _nsFrame[g] = _frame;
            return r;
        }

        /// <param name="pos">Per region vertex: current world position (without offsets).</param>
        /// <param name="nrm">Per region vertex: current world normal.</param>
        /// <param name="outTarget">Per region vertex: target world offset.</param>
        /// <returns>True if any vertex is in contact.</returns>
        public bool Solve(Vector3[] pos, Vector3[] nrm, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] outTarget)
        {
            int gc = _gc;
            _sw.Restart(); _mark = 0;
            _frame++;
            _t.Gather(pos, _pos);
            _t.Gather(nrm, _n0);
            if (!_edgesMeasured) MeasureEdges();

            // Region bounds → shapes that can touch it at all.
            _near.Clear();
            _nearIdx.Clear();
            _nearKey.Clear();
            _srcCount.Clear();
            _keysUsed.Clear();
            if (shapes.Count > 0)
            {
                var box = Box3.Empty;
                for (int g = 0; g < gc; g++) box.Encapsulate(_pos[g]);
                box = box.Expanded(p.MaxDepth); // a bulge can move skin into shapes that do not touch it at rest
                for (int s = 0; s < shapes.Count; s++)
                {
                    // Which collider this is from frame to frame: its source and, as several shapes share one (the
                    // capsules of a hand), which of that source's shapes (its Part, else its order among them).
                    int src = shapes[s].SourceId, ord = shapes[s].Part;
                    if (src != 0 && ord < 0) { _srcCount.TryGetValue(src, out ord); _srcCount[src] = ord + 1; }
                    var b = shapes[s].Bounds.Expanded(p.Skin);
                    if (!b.Overlaps(box)) continue;
                    if (_near.Count == _nearBounds.Length) System.Array.Resize(ref _nearBounds, _nearBounds.Length * 2);
                    _nearBounds[_near.Count] = b;
                    _near.Add(shapes[s]);
                    _nearIdx.Add(s);
                    int key = src != 0 ? unchecked(src * 64 + ord) : -1 - s;
                    // Two shapes with one key (a source's parts numbered twice) would share their history: the second
                    // gets one of its own.
                    while (!_keysUsed.Add(key)) key = unchecked(key * 31 + 17);
                    _nearKey.Add(key);
                }
            }
            { var swap = _wasTouching; _wasTouching = _touching; _touching = swap; }
            _shiftedUsed = 0;
            ApplyEase(p, true);
            BuildCandidates();
            Tick(0);

            MeasurePatches(p.Skin);
            if (StartEase(p)) { ApplyEase(p, false); BuildCandidates(); MeasurePatches(p.Skin); }
            if (_pressDir.Count > 0)
            {
                _easeDrop.Clear();
                foreach (var k in _pressDir.Keys) if (!_touching.Contains(k) && !_ease.ContainsKey(k)) _easeDrop.Add(k);
                foreach (var k in _easeDrop) _pressDir.Remove(k);
            }

            // 1. Contacts.
            bool any = false;
            System.Array.Copy(_raw, _prevRaw, gc); // all of last frame's, before any is replaced (HeldBeside reads them)
            System.Array.Copy(_rawKey, _prevKey, gc);
            for (int g = 0; g < gc; g++)
            {
                _dx[g] = _dy[g] = _dz[g] = 0f;
                _pinned[g] = false;
                _raw[g] = Vector3.zero; _force[g] = Vector3.zero;
                _rawShape[g] = -1; _rawKey[g] = int.MinValue;
                if (_mask[g] <= 0f || _near.Count == 0) continue;
                var pg = _pos[g];
                if (!DeepestPush(pg, _prevRaw[g], _prevKey[g], g, p.Skin, out var target, out int nearIdx, out var nearPush, out float inDepth)) continue;
                float x = target.x - pg.x, y = target.y - pg.y, z = target.z - pg.z;
                _raw[g] = new Vector3(x, y, z);
                _force[g] = nearPush.x * x + nearPush.y * y + nearPush.z * z > 0f ? nearPush : _raw[g];
                _rawShape[g] = _nearIdx[nearIdx];
                _rawKey[g] = _nearKey[nearIdx];
                float m = Mathf.Sqrt(x * x + y * y + z * z);
                // Hidden: its nearest way out is deeper than Max depth (skin in another body standing in this one),
                // faded. Skin a collider carries in (along its patch's way, or in its shadow once it passed the skin's
                // rest point) goes no deeper than Max depth, like the skin around it: faded too (an arm deep under the
                // breast carried it 88 mm in), it stood at half that while its free neighbours went the full Max
                // depth, and the sheet tore.
                _hidden[g] = inDepth > p.MaxDepth;
                if (m > p.MaxDepth) { float k = _hidden[g] ? DepthScale(m, p.MaxDepth) : p.MaxDepth / m; x *= k; y *= k; z *= k; }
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

            // 2. Spread: screened relaxation over the zone around the contacts. The area-weighted mean over the neighbours
            // is u + (h²/4)∇²u, so a decay of 1/(1 + h²/(4λ²)) per group makes λ a length in the body (the skin around a
            // contact follows it over about λ), whatever the mesh resolution.
            float lambda = p.SpreadLength;
            if (lambda != _decayRadius)
            {
                float inv = 1f / (4f * lambda * lambda);
                for (int g = 0; g < gc; g++) _decay[g] = 1f / (1f + _edge2[g] * inv);
                _decayRadius = lambda;
            }
            // The zone reaches 3λ along the skin (by distance, not by edges: the nipple is meshed 10–20× finer than the
            // rest of the breast); hops only order the sweeps.
            float reachDist = Mathf.Max(3f * lambda, 4f * _meanEdge);
            _t.HopDistance(_pinned, MaxHops, _hops, _pos, reachDist, _dist);
            int reach = 0;
            for (int q = 0; q < _t.ReachedCount; q++) { int h = _hops[_t.Reached[q]]; if (h > reach) reach = h; }
            GatherNormals(nrm);
            // Active groups in order of their distance from the contacts (counting sort by hops): a Gauss-Seidel sweep
            // outward carries the dent across the whole zone at once, the sweep back inward evens it out.
            if (_hopCount.Length < reach + 2) _hopCount = new int[reach + 2];
            System.Array.Clear(_hopCount, 0, _hopCount.Length);
            int na = 0;
            _deepest = 0f;
            for (int g = 0; g < gc; g++)
                if (_pinned[g] && InSweep(g)) { float cm = new Vector3(_dx[g], _dy[g], _dz[g]).magnitude; if (cm > _deepest) _deepest = cm; }
            for (int g = 0; g < gc; g++)
            {
                if (!InSweep(g)) continue;
                _hopCount[_hops[g]]++;
                na++;
                if (_pinned[g])
                {
                    var c = new Vector3(_dx[g], _dy[g], _dz[g]);
                    _contact[g] = c;
                    // Warm start from last frame's field too (it may lie deeper than the push), held to the push.
                    if (_hasPrev)
                    {
                        var held = HoldContact(g, new Vector3(_fx[g], _fy[g], _fz[g]));
                        _dx[g] = held.x; _dy[g] = held.y; _dz[g] = held.z;
                    }
                    continue;
                }
                // Warm start: the field moves little from frame to frame, so a few sweeps keep it converged.
                if (_hasPrev) { _dx[g] = _fx[g]; _dy[g] = _fy[g]; _dz[g] = _fz[g]; }
                else { _dx[g] = _dy[g] = _dz[g] = 0f; }
            }
            for (int h = 0, run = 0; h < _hopCount.Length; h++) { int c = _hopCount[h]; _hopCount[h] = run; run += c; }
            for (int g = 0; g < gc; g++)
            {
                if (!InSweep(g)) continue;
                _active[_hopCount[_hops[g]]++] = g;
            }
            int iters = _hasPrev ? 2 : ColdSweeps;
            LastActive = na; LastIters = iters;
            Tick(2);
            var nbStart = _t.NbStart;
            var nbIdx = _t.NbIdx;
            for (int it = 0; it < 2 * iters; it++)
            {
                bool outward = (it & 1) == 0;
                for (int i = 0; i < na; i++)
                {
                    int g = _active[outward ? i : na - 1 - i];
                    float sx = 0f, sy = 0f, sz = 0f;
                    for (int k = nbStart[g]; k < nbStart[g + 1]; k++)
                    {
                        int n = nbIdx[k];
                        float w = _nbW[k];
                        sx += _dx[n] * w; sy += _dy[n] * w; sz += _dz[n] * w;
                    }
                    float d = _decay[g];
                    sx *= d; sy *= d; sz *= d;
                    // Over-relaxation: the zone settles in a few sweeps instead of dozens.
                    sx = _dx[g] + Omega * (sx - _dx[g]); sy = _dy[g] + Omega * (sy - _dy[g]); sz = _dz[g] + Omega * (sz - _dz[g]);
                    if (_pinned[g])
                    {
                        var held = HoldContact(g, new Vector3(sx, sy, sz));
                        sx = held.x; sy = held.y; sz = held.z;
                    }
                    _dx[g] = sx; _dy[g] = sy; _dz[g] = sz;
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
                float ringStart = reachDist / 3f, ringLen = reachDist - ringStart;
                float wsum = 0f;
                for (int g = 0; g < gc; g++)
                {
                    float t = _hops[g] == int.MaxValue || _pinned[g] ? -1f : (_dist[g] - ringStart) / ringLen;
                    _ringW[g] = t > 0f && t < 1f ? Mathf.Sin(Mathf.PI * t) : 0f;
                    wsum += _ringW[g] * _mask[g] * area[g];
                }
                LastLost = lost; LastWsum = wsum;
                if (lost > 0f && wsum > 0f)
                {
                    // The ring rises no more than a quarter of its width: skin does not stand up in a ridge next to a
                    // deep press (crossed arms deep in both breasts left a narrow ring for half their volume, 31 mm
                    // high, and it folded); the rest goes into the breast as a whole (it gives way).
                    float peak = Mathf.Min(p.BulgeShare * lost / wsum, MaxBulgeSlope * ringLen);
                    for (int g = 0; g < gc; g++) { _tx[g] = _dx[g]; _ty[g] = _dy[g]; _tz[g] = _dz[g]; }
                    AddBulge(peak, false);
                    Reproject(p.Skin, p.MaxDepth, true);
                    // Where a collider clipped the bulge, give the clipped volume to the rest of the ring (once).
                    float clipped = 0f, free = 0f;
                    for (int g = 0; g < gc; g++)
                    {
                        if (_ringW[g] == 0f) continue;
                        var n = SmoothNormal(g);
                        float want = peak * _ringW[g] * _mask[g];
                        float got = (_dx[g] - _tx[g]) * n.x + (_dy[g] - _ty[g]) * n.y + (_dz[g] - _tz[g]) * n.z;
                        _clip[g] = got < want * 0.999f;
                        if (_clip[g]) clipped += (want - got) * area[g];
                        else free += _ringW[g] * _mask[g] * area[g];
                    }
                    if (clipped > 0f && free > 0f && peak < MaxBulgeSlope * ringLen)
                    {
                        AddBulge(Mathf.Min(clipped / free, MaxBulgeSlope * ringLen - peak), true);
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
                if (_ringW[g] == 0f) continue;
                if (skipClipped && _clip[g]) continue;
                float a = k * _ringW[g] * _mask[g];
                // Along the smoothed normal: the nipple rises with the areola instead of its sides being pushed apart.
                var n = SmoothNormal(g);
                _dx[g] += n.x * a; _dy[g] += n.y * a; _dz[g] += n.z * a;
            }
        }

        /// <summary>A contact group as an obstacle for the spread. It stays on the line its collider pushed it along
        /// (friction holds it, it does not slide across). Along that line it goes at least as far as the collider pushes
        /// it, and further only if the tissue around pulls it there, never further than the deepest contact pushes
        /// (elastic tissue does not sink below what presses it; without that bound contact and field drove each other
        /// deeper every frame). So the contact zone shrinks to where the collider really holds the skin, and the skin
        /// around a thin collider sinks in smoothly instead of standing at rest next to it. Further along the push only
        /// moves the skin away from its collider (it is convex): pulled along its own normal instead, skin at the steep
        /// rim of a wrap was dragged over the collider.</summary>
        private Vector3 HoldContact(int g, Vector3 s)
        {
            var c = _contact[g];
            if (c == Vector3.zero) return s;
            float dc = c.magnitude;
            float ux = c.x / dc, uy = c.y / dc, uz = c.z / dc;
            float d = s.x * ux + s.y * uy + s.z * uz;
            if (d < dc) d = dc;
            float cap = _deepest > dc ? _deepest : dc;
            if (d > cap) d = cap;
            return new Vector3(ux * d, uy * d, uz * d);
        }

        /// <summary>Groups the spread updates: within reach and on the region; contacts too (as obstacles), except those
        /// faded for depth (skin hidden in another body keeps its faded push).</summary>
        private bool InSweep(int g) =>
            _hops[g] != int.MaxValue && _mask[g] > 0f && !(_pinned[g] && _hidden[g]);

        /// <summary>Scale for a contact push of length <paramref name="m"/>: full up to maxDepth, then fading to nothing at
        /// twice that. Skin that deep inside a collider is hidden in it (another body standing in this one); pushing it
        /// maxDepth in whatever direction only crumples it.</summary>
        public static float DepthScale(float m, float maxDepth)
        {
            if (m <= maxDepth) return 1f;
            if (m >= 2f * maxDepth) return 0f;
            return maxDepth * (2f - m / maxDepth) / m;
        }

        /// <summary>Skin the spread or the bulge moved into a collider goes back the way it came until it is out, toward its
        /// rest position: that lies outside, so the way out is on that line and the skin never jumps to the far side of
        /// a collider it was pulled into. Contacts are left alone: they are held on their push's line, at or beyond
        /// where it leaves the collider.</summary>
        private void Reproject(float skin, float maxDepth, bool ringOnly)
        {
            for (int g = 0; g < _gc; g++)
            {
                if (_pinned[g] || (_dx[g] == 0f && _dy[g] == 0f && _dz[g] == 0f)) continue;
                if (ringOnly && _ringW[g] == 0f) continue;
                float bx = -_dx[g], by = -_dy[g], bz = -_dz[g];
                float bl = Mathf.Sqrt(bx * bx + by * by + bz * bz);
                if (bl < MinOffset) continue;
                var pg = _pos[g];
                if (!ExitAlong(new Vector3(pg.x + _dx[g], pg.y + _dy[g], pg.z + _dz[g]), new Vector3(bx / bl, by / bl, bz / bl), g, skin, out var target)) continue;
                float m = _mask[g];
                float x = (target.x - pg.x) * m, y = (target.y - pg.y) * m, z = (target.z - pg.z) * m;
                // Deep inside a thick collider (another body standing in this one) the surface can be far away: no
                // further than a contact may push.
                float len = Mathf.Sqrt(x * x + y * y + z * z);
                if (len > maxDepth) { float k = maxDepth / len; x *= k; y *= k; z *= k; }
                _dx[g] = x; _dy[g] = y; _dz[g] = z;
            }
        }

        /// <summary>Where <paramref name="point"/> leaves every collider it is in, moving along <paramref name="dir"/> (the
        /// furthest exit: the colliders are convex, so past it the point is in none of them along that line). Skin that
        /// went the way a collider presses its patch (carried in with the skin around, into it) leaves it that way, on
        /// its body side: back along its offset it came out in front of the collider while its neighbours lay behind
        /// it, and the sheet tore (the nipple under a forearm, crossed arms).</summary>
        private bool ExitAlong(Vector3 point, Vector3 dir, int g, float skin, out Vector3 best)
        {
            best = point;
            ref var u = ref _nearUnion;
            if (point.x < u.Min.x || point.x > u.Max.x || point.y < u.Min.y || point.y > u.Max.y || point.z < u.Min.z || point.z > u.Max.z) return false;
            float bestLen = -1f;
            int cx = (int)((point.x - _gridMin.x) / _gridH), cy = (int)((point.y - _gridMin.y) / _gridH), cz = (int)((point.z - _gridMin.z) / _gridH);
            if (cx >= _gridNx) cx = _gridNx - 1; if (cy >= _gridNy) cy = _gridNy - 1; if (cz >= _gridNz) cz = _gridNz - 1;
            if (cx < 0) cx = 0; if (cy < 0) cy = 0; if (cz < 0) cz = 0;
            int cell = (cz * _gridNy + cy) * _gridNx + cx;
            for (int k = _shapeCellStart[cell], ke = _shapeCellStart[cell + 1]; k < ke; k++)
            {
                int s = _shapeCellIdx[k];
                ref var b = ref _nearBounds[s];
                if (point.x < b.Min.x || point.x > b.Max.x || point.y < b.Min.y || point.y > b.Max.y || point.z < b.Min.z || point.z > b.Max.z) continue;
                if (!_near[s].Push(point, skin, out _)) continue;
                var d = dir;
                var pd = PatchDir(_nearKey[s], g);
                if (pd != Vector3.zero && Vector3.Dot(pd, dir) < 0f) d = pd;
                var t = _near[s].PushAlong(point, d, skin);
                float len = (t - point).sqrMagnitude;
                if (len > bestLen) { bestLen = len; best = t; }
            }
            return bestLen >= 0f;
        }

        /// <param name="side">The push this skin point got last frame (zero if none).</param>
        /// <param name="sideKey">The <see cref="Key"/> of the collider that gave it: the history holds only for that
        /// collider (squeezed between two, the deepest can change from frame to frame).</param>
        /// <param name="g">The group (its smoothed skin normal and breast side).</param>
        /// <remarks>Skin a collider presses into the body is pushed along the way that collider presses its contact patch
        /// on this breast (<see cref="MeasurePatches"/>), onto the collider's body-side surface: the skin under it moves
        /// with it as one, friction holds it, it does not slide around the collider, and on the curved breast the paths
        /// of neighbours do not cross. The nearest surface instead turns from "into the body" to "over / under the
        /// collider" as a collider is pressed deeper than its radius, and the skin just above and below its axis tore
        /// apart and closed over it. Which skin takes that way: skin the collider held last frame (pushed inward),
        /// however deep the collider goes; and skin it newly touches on the patch's side of it (its nearest surface
        /// leads that way too). Skin it newly touches on its far side (it only grazes it there), and the first touch of
        /// a collider pressing outward (from inside the body; a pose loaded with a hand already deep in the breast),
        /// take the nearest surface; skin pushed outward keeps last frame's direction when the push turns by more than
        /// 60°.</remarks>
        /// <param name="nearPush">The push to the chosen collider's nearest surface (the skin can be pushed another way).</param>
        /// <param name="inDepth">How deep the point lies in the chosen collider (0 for skin carried in its shadow).</param>
        /// <summary>How far the dent must have carried skin in (world units: 1 mm) for its way there to count when a
        /// collider reaches it.</summary>
        private const float CarriedMin = 0.01f;

        private bool DeepestPush(Vector3 point, Vector3 side, int sideKey, int g, float skin, out Vector3 best, out int bestIndex, out Vector3 nearPush, out float inDepth)
        {
            best = point;
            bestIndex = -1;
            nearPush = Vector3.zero;
            inDepth = 0f;
            ref var u = ref _nearUnion;
            bool heldIn = KeepSide && side != Vector3.zero && Vector3.Dot(side, SmoothNormal(g)) < 0f;
            if (!heldIn && (point.x < u.Min.x || point.x > u.Max.x || point.y < u.Min.y || point.y > u.Max.y || point.z < u.Min.z || point.z > u.Max.z)) return false;
            float bestDepth = -1f;
            // The shapes whose bounds hold the point (its candidates, in shape order), and the one that held it last
            // frame where it is not among them (it may carry the skin on in its shadow).
            int sideS = heldIn && _keyIdx.TryGetValue(sideKey, out int si) ? si : -1;
            for (int c = _candStart[g], ce = _candStart[g + 1]; ;)
            {
                int next = c < ce ? _candIdx[c] : int.MaxValue;
                int s; bool inBox;
                if (sideS >= 0 && sideS < next) { s = sideS; inBox = false; sideS = -1; }
                else if (next == int.MaxValue) break;
                else { s = next; c++; inBox = true; if (s == sideS) sideS = -1; }
                Vector3 t;
                if (!inBox || !_near[s].Push(point, skin, out t))
                {
                    // Skin this collider held, pressed in, that it has passed (pressed deeper than it is thick, the
                    // skin's rest point lies behind it): it stays carried in front of it while the collider lies on its
                    // way in. Released, it took its rest place behind the collider while its neighbours, still inside,
                    // were carried to the front, and the sheet tore across the collider's flanks.
                    if (!heldIn || _nearKey[s] != sideKey || !_near[s].RaysFromOutside) continue;
                    t = _near[s].PushAlong(point, side.normalized, skin);
                    if (t == point) continue;
                    // Only while it carries the skin on: where the skin was last frame (a collider that jumped, a pose
                    // loaded, lets go of what it held; held on, that skin was pinned wherever the ray met it).
                    float cx = t.x - point.x - side.x, cy = t.y - point.y - side.y, cz = t.z - point.z - side.z;
                    float tol = 0.5f * _near[s].Thickness;
                    if (cx * cx + cy * cy + cz * cz > tol * tol) continue;
                    float hx = t.x - point.x, hy = t.y - point.y, hz = t.z - point.z, hd = hx * hx + hy * hy + hz * hz;
                    if (hd > bestDepth) { bestDepth = hd; best = t; bestIndex = s; nearPush = t - point; inDepth = 0f; }
                    continue;
                }
                var nearest = t;
                if (KeepSide)
                {
                    bool own = side != Vector3.zero && _nearKey[s] == sideKey;
                    var normal = SmoothNormal(g);
                    var pd = PatchDir(_nearKey[s], g);
                    // The skin under a pressing collider moves with it as one (along the patch's direction), so
                    // that on the curved breast neighbours' paths into the body do not cross. Skin facing elsewhere
                    // (the far side of a fold the collider sits in) keeps its own way in.
                    var dirIn = -normal;
                    if (pd != Vector3.zero)
                    {
                        float w = Mathf.Clamp01(Vector3.Dot(dirIn, pd) / 0.3f); // own way only where it faces more than ~90° away
                        dirIn = (dirIn * (1f - w) + pd * w).normalized;
                    }
                    bool ownIn = own && Vector3.Dot(side, normal) <= 0f;
                    if (!ownIn && HeldBeside(g, _nearKey[s]))
                    {
                        // Beside skin it carries in, it goes in with that skin: pinned to the collider's flank (the
                        // nearest surface, where it touched first at the rim or came into reach as the breast settled)
                        // it stood still while its neighbours a millimetre away were 14 mm in, and the nipple tore.
                        // Not on that way at all (only within the skin's margin of the flank): it goes with them freely.
                        var ta = _near[s].PushAlong(point, dirIn, skin);
                        if (ta == point || Vector3.Dot(ta - point, dirIn) <= 0f) continue;
                        t = ta;
                    }
                    else if (own && !ownIn)
                    {
                        var d = t - point;
                        if (Vector3.Dot(d, side) < 0.5f * d.magnitude * side.magnitude)
                            t = _near[s].PushAlong(point, side.normalized, skin);
                    }
                    // Skin the collider held last frame stays on the patch's way however deep the collider goes. Skin
                    // it newly touches takes it when it lies on the patch's side of the collider (its nearest surface
                    // leads that way too: at the rim, so it joins the patch instead of being pushed over the
                    // collider), and the nearest surface when it lies on the far side (the collider only grazes it).
                    else if (own || Vector3.Dot(t - point, dirIn) > 0f)
                    {
                        t = _near[s].PushAlong(point, dirIn, skin);
                    }
                    // Skin the dent around the collider carried in last frame, not held by it, that comes into its reach
                    // (an arm dragged through the breast deeper than it is thick reaches the skin below it, carried in
                    // behind it): of its way out as the rules give it and the way it was carried, the one that leaves it
                    // nearer where it was. Taken at its rest point, in front of the arm, it jumped 30 mm back out in
                    // front of it while its neighbours stayed behind, and the sheet tore along the arm.
                    if (!own && _hasPrev)
                    {
                        var f = new Vector3(_fx[g], _fy[g], _fz[g]);
                        if (f.sqrMagnitude > CarriedMin * CarriedMin && Vector3.Dot(f, normal) < 0f)
                        {
                            var was = point + f;
                            var tf = _near[s].PushAlong(point, f.normalized, skin);
                            if (tf != point && (tf - was).sqrMagnitude < (t - was).sqrMagnitude) t = tf;
                        }
                    }
                }
                float x = t.x - point.x, y = t.y - point.y, z = t.z - point.z;
                float depth = x * x + y * y + z * z;
                if (depth > bestDepth) { bestDepth = depth; best = t; bestIndex = s; nearPush = nearest - point; inDepth = nearPush.magnitude; }
            }
            return bestDepth >= 0f;
        }

        /// <summary>Whether collider <paramref name="key"/> pressed a neighbour of group <paramref name="g"/> into the body
        /// last frame.</summary>
        private bool HeldBeside(int g, int key)
        {
            var start = _t.NbStart; var idx = _t.NbIdx;
            for (int k = start[g]; k < start[g + 1]; k++)
            {
                int n = idx[k];
                if (_prevKey[n] == key && _prevRaw[n] != Vector3.zero && Vector3.Dot(_prevRaw[n], SmoothNormal(n)) < 0f) return true;
            }
            return false;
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
