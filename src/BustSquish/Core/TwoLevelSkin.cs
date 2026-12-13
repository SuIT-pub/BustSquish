using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>A region's skin on a split mesh, solved at two resolutions: a coarse net over the original vertices
    /// (everything that presses, every solve), and the full net only in a window around hands and fingers
    /// (<see cref="FineWindow"/>). Added vertices outside the window take the mean of their parents. Without added
    /// vertices in the region it is the coarse net alone, the same as one net over the region.</summary>
    public sealed class TwoLevelSkin
    {
        public readonly RegionTopology Full, Coarse;
        public readonly SkinSolver FineNet, CoarseNet;
        public readonly FineLevel Level;
        /// <summary>Region indices of the coarse net's vertices (its vertex k is region vertex CoarseRegion[k]).</summary>
        public int[] CoarseRegion => Level.Coarse;
        /// <summary>Groups of the last fine solve (0: none ran).</summary>
        public int LastWindow { get; private set; }
        /// <summary>Dev switch: the fine net under hands (off: the coarse net alone).</summary>
        public static bool FineOn = true;
        /// <summary>Dev: Stopwatch ticks of the coarse solve, the window selection and the fine solve since the last clear.</summary>
        public static readonly long[] Ticks = new long[3];

        private readonly float[] _fullGroupMask;
        private readonly Vector3[] _cPos, _cNrm, _cOut, _interp, _gOff, _gPos;
        private readonly List<int> _active = new List<int>();
        private float[]? _coarseGap;

        public TwoLevelSkin(Vector3[] meshRest, int[] meshTriangles, int[] originalTriangles, int[] regionVertices, float[] regionMask,
            byte[] regionSide, int originalCount, int[] parents)
        {
            Level = new FineLevel(regionVertices, originalCount, parents);
            Full = RegionTopology.Build(meshRest, meshTriangles, regionVertices);
            FineNet = new SkinSolver(Full, regionMask) { GroupSide = BreastPush.GroupSides(Full, regionSide) };
            int cn = Level.Coarse.Length;
            var cVerts = new int[cn]; var cMask = new float[cn]; var cSide = new byte[cn];
            for (int k = 0; k < cn; k++) { int i = Level.Coarse[k]; cVerts[k] = regionVertices[i]; cMask[k] = regionMask[i]; cSide[k] = regionSide[i]; }
            Coarse = Level.HasSplit ? RegionTopology.Build(meshRest, originalTriangles, cVerts) : RegionTopology.Build(meshRest, meshTriangles, cVerts);
            CoarseNet = new SkinSolver(Coarse, cMask) { GroupSide = BreastPush.GroupSides(Coarse, cSide) };
            _cPos = new Vector3[cn]; _cNrm = new Vector3[cn]; _cOut = new Vector3[cn];
            int c = regionVertices.Length;
            _interp = new Vector3[c];
            _gOff = new Vector3[Full.GroupCount]; _gPos = new Vector3[Full.GroupCount];
            _fullGroupMask = new float[Full.GroupCount];
            for (int g = 0; g < Full.GroupCount; g++) _fullGroupMask[g] = regionMask[Full.Rep[g]];
        }

        /// <summary>Gap per group of the full net (garments' finger gap); the coarse net takes each of its groups' value.</summary>
        public void SetExtraGap(float[]? fullGroupGap)
        {
            FineNet.ExtraGap = fullGroupGap;
            if (fullGroupGap == null) { CoarseNet.ExtraGap = null; return; }
            if (_coarseGap == null || _coarseGap.Length != Coarse.GroupCount) _coarseGap = new float[Coarse.GroupCount];
            for (int g = 0; g < Coarse.GroupCount; g++) _coarseGap[g] = fullGroupGap[Full.Group[Level.Coarse[Coarse.Rep[g]]]];
            CoarseNet.ExtraGap = _coarseGap;
        }

        /// <param name="pos">The region's skin now (per region vertex).</param>
        /// <param name="outTarget">Offsets per region vertex.</param>
        /// <returns>Whether anything moved.</returns>
        public bool Solve(Vector3[] pos, Vector3[] nrm, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] outTarget)
        {
            var cr = Level.Coarse;
            for (int k = 0; k < cr.Length; k++) { _cPos[k] = pos[cr[k]]; _cNrm[k] = nrm[cr[k]]; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bool moved = CoarseNet.Solve(_cPos, _cNrm, shapes, p, _cOut);
            Level.Interpolate(_cOut, outTarget);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); Ticks[0] += t1 - t0;
            LastWindow = 0;
            if (!Level.HasSplit) return moved;
            if (!FineOn) { Skip(); return moved; }
            Full.Gather(pos, _gPos);
            int sel = FineWindow.Select(Full, _gPos, shapes, FineWindow.Current, _active);
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp(); Ticks[1] += t2 - t1;
            if (sel == 0) { Skip(); return moved; }
            // The held groups: the coarse result, without the mask (the fine net masks its output itself).
            System.Array.Copy(outTarget, _interp, outTarget.Length);
            Full.Gather(outTarget, _gOff);
            for (int g = 0; g < _gOff.Length; g++) { float m = _fullGroupMask[g]; _gOff[g] = m > 1e-4f ? _gOff[g] / m : Vector3.zero; }
            _skipped = false;
            FineNet.SetWindow(_active);
            FineNet.Hold(_gOff);
            moved |= FineNet.Solve(pos, nrm, shapes, p, outTarget);
            LastWindow = FineNet.LastActive;
            // Outside the window exactly the coarse result (no rounding through the mask).
            if (_isActive.Length != Full.GroupCount) _isActive = new bool[Full.GroupCount];
            foreach (int g in _active) _isActive[g] = true;
            var grp = Full.Group;
            for (int i = 0; i < outTarget.Length; i++) if (!_isActive[grp[i]]) outTarget[i] = _interp[i];
            foreach (int g in _active) _isActive[g] = false;
            Ticks[2] += System.Diagnostics.Stopwatch.GetTimestamp() - t2;
            return moved;
        }

        private bool[] _isActive = new bool[0];
        private bool _skipped = true;

        /// <summary>No fine solve this tick: the fine net forgets its history (once), so a hand coming back starts from the
        /// coarse result where it is then.</summary>
        private void Skip()
        {
            if (_skipped) return;
            _skipped = true;
            FineNet.Forget();
        }
    }
}
