using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Skin over the ribcage (around and under the breast) has only a thin layer over bone, and a breast can be
    /// pressed flat but not into the chest. Per region vertex a softly approached limit on the inward depth: the chest
    /// maximum plus how far the skin stands in front of the chest wall. The wall is a plane per breast, through its root
    /// bone across its forward direction, at the height of the chest skin around it (bone weights alone do not tell:
    /// under a small breast skin with full breast weight lies on the ribs).</summary>
    public static class ChestLimit
    {
        /// <summary>Share of the chest skin (bust weight below <see cref="RegionSelect.MinBustWeight"/>) behind the wall.</summary>
        public const float WallQuantile = 0.9f;

        /// <param name="height">Per region vertex: how far in front of its breast's root plane it lies.</param>
        /// <param name="left">Wall height of the left breast (NaN: no chest skin there).</param>
        public static void Wall(float[] height, float[] bustWeight, byte[] side, out float left, out float right)
        {
            var l = new System.Collections.Generic.List<float>();
            var r = new System.Collections.Generic.List<float>();
            for (int i = 0; i < height.Length; i++)
                if (bustWeight[i] < RegionSelect.MinBustWeight) (side[i] == 0 ? l : r).Add(height[i]);
            left = Quantile(l); right = Quantile(r);
        }

        private static float Quantile(System.Collections.Generic.List<float> v)
        {
            if (v.Count == 0) return float.NaN;
            v.Sort();
            return v[(int)(WallQuantile * (v.Count - 1))];
        }

        /// <param name="wallLeft">From <see cref="Wall"/> (NaN: no limit on that side).</param>
        /// <param name="chestMax">Deepest the chest skin dents (world units).</param>
        public static void Limits(float[] height, byte[] side, float wallLeft, float wallRight, float chestMax, float[] outLimit)
        {
            for (int i = 0; i < height.Length; i++)
            {
                float wall = side[i] == 0 ? wallLeft : wallRight;
                outLimit[i] = float.IsNaN(wall) ? float.PositiveInfinity : chestMax + Mathf.Max(0f, height[i] - wall);
            }
        }

        /// <summary>Holds each inward depth under its limit (smoothly: depth' = limit · tanh(depth / limit)); the outward
        /// bulge and the sideways stretch stay. Measured along the normal of each vertex's weld group (its first vertex):
        /// vertices at one position (UV and normal seams) move alike and the seam stays shut.</summary>
        /// <param name="group">Per vertex: its weld group (see <see cref="RegionTopology.Group"/>).</param>
        /// <param name="rep">Per group: its first vertex (see <see cref="RegionTopology.Rep"/>).</param>
        public static void Apply(Vector3[] offset, Vector3[] nrm, float[] limit, int[] group, int[] rep)
        {
            for (int i = 0; i < offset.Length; i++)
            {
                int r = rep[group[i]];
                float lim = limit[r];
                if (float.IsPositiveInfinity(lim)) continue;
                var n = nrm[r];
                float d = -Vector3.Dot(offset[i], n);
                if (d <= 0f) continue;
                float held = lim > 0f ? lim * Tanh(d / lim) : 0f;
                offset[i] += n * (d - held);
            }
        }

        private static float Tanh(float x)
        {
            if (x > 10f) return 1f;
            float e = Mathf.Exp(2f * x);
            return (e - 1f) / (e + 1f);
        }
    }
}
