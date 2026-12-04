using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Quasi-static squish of the breast region, per weld group: contacts are pushed onto the collider
    /// surfaces, the dent spreads softly over the surface, and a share of the lost volume bulges out around it.
    /// Allocation-free per call after construction.</summary>
    public sealed class SquishSolver
    {
        private readonly RegionTopology _t;
        private readonly float[] _mask;        // per group
        private readonly float[] _avgEdge;     // per group
        private readonly Vector3[] _pos, _nrm, _d, _d2;
        private readonly bool[] _pinned;
        private readonly int[] _hops;
        private readonly List<int> _active = new List<int>();
        private readonly List<Shape> _near = new List<Shape>();

        public SquishSolver(RegionTopology topology, float[] maskPerVertex)
        {
            _t = topology;
            int g = topology.GroupCount;
            _mask = new float[g];
            for (int i = 0; i < g; i++) _mask[i] = maskPerVertex[topology.Rep[i]];
            _pos = new Vector3[g]; _nrm = new Vector3[g]; _d = new Vector3[g]; _d2 = new Vector3[g];
            _pinned = new bool[g];
            _hops = new int[g];
            _avgEdge = new float[g]; // measured from world positions on the first Solve
        }

        private bool _edgesMeasured;
        private float _meanEdgeMeasured;

        private void MeasureEdges()
        {
            int g = _t.GroupCount;
            double sum = 0; int n = 0;
            for (int a = 0; a < g; a++)
            {
                float s = 0f;
                foreach (int b in _t.Neighbors[a]) s += (_pos[b] - _pos[a]).magnitude;
                int c = _t.Neighbors[a].Length;
                _avgEdge[a] = c > 0 ? s / c : 0f;
                sum += s; n += c;
            }
            _meanEdgeMeasured = n > 0 ? (float)(sum / n) : 0.01f;
            _edgesMeasured = true;
        }

        /// <param name="pos">Per region vertex: current world position (without offsets).</param>
        /// <param name="nrm">Per region vertex: current world normal.</param>
        /// <param name="outTarget">Per region vertex: target world offset.</param>
        /// <returns>True if any vertex is in contact.</returns>
        public bool Solve(Vector3[] pos, Vector3[] nrm, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] outTarget)
        {
            int gc = _t.GroupCount;
            _t.Gather(pos, _pos);
            GatherNormals(nrm);
            if (!_edgesMeasured) MeasureEdges();

            // Region bounds → shapes that can touch it at all.
            _near.Clear();
            if (shapes.Count > 0)
            {
                var box = Box3.Empty;
                for (int g = 0; g < gc; g++) box.Encapsulate(_pos[g]);
                box = box.Expanded(p.Skin);
                for (int s = 0; s < shapes.Count; s++)
                    if (shapes[s].Bounds.Overlaps(box)) _near.Add(shapes[s]);
            }

            // 1. Contacts.
            bool any = false;
            for (int g = 0; g < gc; g++)
            {
                _d[g] = Vector3.zero;
                _pinned[g] = false;
                if (_mask[g] <= 0f || _near.Count == 0) continue;
                if (DeepestPush(_pos[g], p.Skin, out var target))
                {
                    var d = target - _pos[g];
                    float m = d.magnitude;
                    if (m > p.MaxDepth) d *= p.MaxDepth / m;
                    _d[g] = d;
                    _pinned[g] = true;
                    any = true;
                }
            }
            if (!any)
            {
                for (int i = 0; i < outTarget.Length; i++) outTarget[i] = Vector3.zero;
                return false;
            }

            // 2. Spread: screened relaxation over the active zone around the contacts.
            float radius = p.FalloffRadius;
            int iters = Mathf.Clamp(Mathf.CeilToInt(2f * radius / Mathf.Max(_meanEdgeMeasured, 1e-4f)), 4, 40);
            _t.HopDistance(_pinned, iters, _hops);
            _active.Clear();
            for (int g = 0; g < gc; g++)
                if (_hops[g] != int.MaxValue && !_pinned[g] && _mask[g] > 0f) _active.Add(g);
            for (int it = 0; it < iters; it++)
            {
                foreach (int g in _active)
                {
                    var nb = _t.Neighbors[g];
                    var sum = Vector3.zero;
                    float wsum = 0f;
                    foreach (int n in nb)
                    {
                        float w = _t.Area[n];
                        sum += _d[n] * w;
                        wsum += w;
                    }
                    float decay = Mathf.Exp(-_avgEdge[g] / radius);
                    _d2[g] = wsum > 0f ? sum * (decay / wsum) : Vector3.zero;
                }
                foreach (int g in _active) _d[g] = _d2[g];
            }

            // Dent is limited by the mask (region edge fades out).
            for (int g = 0; g < gc; g++) if (_d[g] != Vector3.zero) _d[g] *= _mask[g];

            // 3. Bulge: give back a share of the pushed-in volume in a ring around the contacts.
            if (p.BulgeShare > 0f)
            {
                float lost = 0f;
                for (int g = 0; g < gc; g++)
                {
                    float inward = -Vector3.Dot(_d[g], _nrm[g]);
                    if (inward > 0f) lost += inward * _t.Area[g];
                }
                int ring = Mathf.Max(2, iters / 3);
                float wsum = 0f;
                for (int g = 0; g < gc; g++)
                {
                    int h = _hops[g];
                    if (_pinned[g] || h == int.MaxValue || h < 1 || h > ring) continue;
                    wsum += Mathf.Sin(Mathf.PI * h / (ring + 1)) * _mask[g] * _t.Area[g];
                }
                if (lost > 0f && wsum > 0f)
                {
                    float k = p.BulgeShare * lost / wsum;
                    for (int g = 0; g < gc; g++)
                    {
                        int h = _hops[g];
                        if (_pinned[g] || h == int.MaxValue || h < 1 || h > ring) continue;
                        _d[g] += _nrm[g] * (k * Mathf.Sin(Mathf.PI * h / (ring + 1)) * _mask[g]);
                    }
                }
            }

            // 4. Nothing that moved may end up inside a collider.
            for (int g = 0; g < gc; g++)
            {
                if (_pinned[g] || _d[g] == Vector3.zero) continue;
                if (DeepestPush(_pos[g] + _d[g], p.Skin, out var target))
                    _d[g] = (target - _pos[g]) * _mask[g];
            }

            _t.Scatter(_d, outTarget);
            return true;
        }

        private bool DeepestPush(Vector3 point, float skin, out Vector3 best)
        {
            best = point;
            float bestDepth = -1f;
            for (int s = 0; s < _near.Count; s++)
            {
                var shape = _near[s];
                if (!shape.Bounds.Expanded(skin).Contains(point)) continue;
                if (!shape.Push(point, skin, out var t)) continue;
                float depth = (t - point).sqrMagnitude;
                if (depth > bestDepth) { bestDepth = depth; best = t; }
            }
            return bestDepth >= 0f;
        }

        private void GatherNormals(Vector3[] nrm)
        {
            int gc = _t.GroupCount;
            for (int g = 0; g < gc; g++) _nrm[g] = Vector3.zero;
            for (int i = 0; i < _t.Count; i++) _nrm[_t.Group[i]] += nrm[i];
            for (int g = 0; g < gc; g++)
            {
                float len = _nrm[g].magnitude;
                _nrm[g] = len > 1e-12f ? _nrm[g] / len : Vector3.up;
            }
        }
    }
}
