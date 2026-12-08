using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Skin over the ribcage (around and under the breast) has only a thin layer over bone: it dents a few mm,
    /// not as deep as breast tissue. Per region vertex a softly approached limit on the inward depth, rising with the
    /// breast-bone weight from the chest maximum to none on breast tissue.</summary>
    public static class ChestLimit
    {
        /// <param name="bustWeight">Per region vertex: summed cf_J_Mune* weight (see <see cref="RegionResult.BustWeight"/>).</param>
        /// <param name="chestMax">Deepest the chest skin dents (world units).</param>
        /// <param name="outLimit">Per region vertex: the depth limit (infinity on breast tissue).</param>
        public static void Limits(float[] bustWeight, float chestMax, float[] outLimit)
        {
            for (int i = 0; i < bustWeight.Length; i++)
            {
                float t = RegionSelect.SmoothStep(RegionSelect.MinBustWeight, RegionSelect.FullBustWeight, bustWeight[i]);
                outLimit[i] = t >= 1f ? float.PositiveInfinity : chestMax / (1f - t);
            }
        }

        /// <summary>Holds each inward depth under its limit (smoothly: depth' = limit · tanh(depth / limit)); the outward
        /// bulge and the sideways stretch stay.</summary>
        public static void Apply(Vector3[] offset, Vector3[] nrm, float[] limit)
        {
            for (int i = 0; i < offset.Length; i++)
            {
                float lim = limit[i];
                if (float.IsPositiveInfinity(lim)) continue;
                float d = -Vector3.Dot(offset[i], nrm[i]);
                if (d <= 0f) continue;
                float held = lim > 0f ? lim * Tanh(d / lim) : 0f;
                offset[i] += nrm[i] * (d - held);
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
