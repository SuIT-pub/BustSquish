using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Which groups of a split region are solved at the fine resolution: those near a hand or finger (shapes
    /// marked <see cref="Shape.Fine"/>), plus one ring of neighbours.</summary>
    public static class FineWindow
    {
        /// <summary>How far around a hand's or finger's bounds the skin is solved finer (world units: 15 mm).</summary>
        public const float Radius = 0.15f;
        /// <summary>The radius in use (dev: tunable while the game runs).</summary>
        public static float Current = Radius;

        private static bool[] _in = new bool[0];
        private static int[] _near = new int[0];

        /// <returns>The groups in the window (0: no fine shape reaches the region).</returns>
        public static int Select(RegionTopology topo, Vector3[] groupPos, IReadOnlyList<Shape> shapes, float radius, List<int> outActive)
        {
            outActive.Clear();
            int gc = topo.GroupCount;
            float r2 = radius * radius;
            bool anyFine = false;
            for (int s = 0; s < shapes.Count; s++) if (shapes[s].Fine) { anyFine = true; break; }
            if (!anyFine) return 0;
            if (_in.Length < gc) _in = new bool[gc];
            System.Array.Clear(_in, 0, gc);
            // One box round every fine shape first: most of the region lies far from the hands.
            var all = Box3.Empty;
            for (int s = 0; s < shapes.Count; s++) if (shapes[s].Fine) { all.Encapsulate(shapes[s].Bounds.Min); all.Encapsulate(shapes[s].Bounds.Max); }
            all = all.Expanded(radius);
            if (_near.Length < gc) _near = new int[gc];
            int nn = 0;
            for (int g = 0; g < gc; g++) if (all.Contains(groupPos[g])) _near[nn++] = g;
            if (nn == 0) return 0;
            for (int s = 0; s < shapes.Count; s++)
            {
                if (!shapes[s].Fine) continue;
                var b = shapes[s].Bounds;
                for (int q = 0; q < nn; q++)
                {
                    int g = _near[q];
                    if (_in[g]) continue;
                    var p = groupPos[g];
                    float dx = p.x < b.Min.x ? b.Min.x - p.x : p.x > b.Max.x ? p.x - b.Max.x : 0f;
                    float dy = p.y < b.Min.y ? b.Min.y - p.y : p.y > b.Max.y ? p.y - b.Max.y : 0f;
                    float dz = p.z < b.Min.z ? b.Min.z - p.z : p.z > b.Max.z ? p.z - b.Max.z : 0f;
                    if (dx * dx + dy * dy + dz * dz <= r2) { _in[g] = true; outActive.Add(g); }
                }
            }
            int core = outActive.Count;
            var st = topo.NbStart; var ix = topo.NbIdx;
            for (int i = 0; i < core; i++)
            {
                int g = outActive[i];
                for (int k = st[g]; k < st[g + 1]; k++) { int n = ix[k]; if (!_in[n]) { _in[n] = true; outActive.Add(n); } }
            }
            return outActive.Count;
        }
    }
}
