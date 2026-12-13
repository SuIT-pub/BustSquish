using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>The two resolutions of a region on a split mesh: the original (coarse) vertices, and the added ones, each
    /// the midpoint of two parents. Offsets solved on the coarse vertices are carried to the added ones as the mean of
    /// their parents (a parent outside the region does not move: zero).</summary>
    public sealed class FineLevel
    {
        /// <summary>Region indices whose mesh vertex is original, in region order.</summary>
        public readonly int[] Coarse;
        /// <summary>Whether the region holds any added vertex.</summary>
        public bool HasSplit => _split.Length > 0;

        // Added vertices of the region in ascending mesh index (a parent is set before its child), with their parents'
        // region indices (-1: outside the region).
        private readonly int[] _split, _pa, _pb;

        public FineLevel(int[] regionVertices, int originalCount, int[] parents)
        {
            var at = new Dictionary<int, int>(regionVertices.Length);
            for (int i = 0; i < regionVertices.Length; i++) at[regionVertices[i]] = i;
            var coarse = new List<int>();
            var split = new List<int>();
            for (int i = 0; i < regionVertices.Length; i++)
            {
                int v = regionVertices[i];
                if (v < originalCount) coarse.Add(i);
                else if (2 * (v - originalCount) + 1 < parents.Length) split.Add(i);
                else coarse.Add(i); // an added vertex without a record: solved like an original one
            }
            Coarse = coarse.ToArray();
            split.Sort((a, b) => regionVertices[a].CompareTo(regionVertices[b]));
            _split = split.ToArray();
            _pa = new int[_split.Length]; _pb = new int[_split.Length];
            for (int k = 0; k < _split.Length; k++)
            {
                int j = 2 * (regionVertices[_split[k]] - originalCount);
                _pa[k] = at.TryGetValue(parents[j], out int a) ? a : -1;
                _pb[k] = at.TryGetValue(parents[j + 1], out int b) ? b : -1;
            }
        }

        /// <summary>coarseValues[k] goes to regionOut[Coarse[k]]; every added vertex gets the mean of its parents.</summary>
        public void Interpolate(Vector3[] coarseValues, Vector3[] regionOut)
        {
            for (int k = 0; k < Coarse.Length; k++) regionOut[Coarse[k]] = coarseValues[k];
            for (int k = 0; k < _split.Length; k++)
            {
                var a = _pa[k] >= 0 ? regionOut[_pa[k]] : Vector3.zero;
                var b = _pb[k] >= 0 ? regionOut[_pb[k]] : Vector3.zero;
                regionOut[_split[k]] = new Vector3((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f);
            }
        }
    }
}
