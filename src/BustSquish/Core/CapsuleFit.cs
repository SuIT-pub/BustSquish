using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Fits a capsule radius to the skin around a bone segment.</summary>
    public static class CapsuleFit
    {
        public const int MinPoints = 8;

        /// <summary>Share of the upper arm, from the shoulder joint, that the upper arm capsule leaves out.</summary>
        public const float UpperArmSkip = 0.25f;

        /// <summary>Where the upper arm capsule starts: a quarter down from the shoulder joint, so that it does not sit in
        /// the armpit, where arm and torso skin merge (a contact there never ends and its grip holds the breast).</summary>
        public static Vector3 UpperArmStart(Vector3 shoulder, Vector3 elbow) => shoulder + (elbow - shoulder) * UpperArmSkip;

        /// <summary>Distance of the points to segment ab, only those projecting into its middle (t 0.1..0.9);
        /// returns the given percentile (a little inside the skin), 0 with fewer than <see cref="MinPoints"/>.</summary>
        public static float Radius(Vector3 a, Vector3 b, IReadOnlyList<Vector3> points, float percentile = 0.4f)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 <= 1e-12f) return 0f;
            var d = new List<float>();
            for (int i = 0; i < points.Count; i++)
            {
                var ap = points[i] - a;
                float t = Vector3.Dot(ap, ab) / len2;
                if (t < 0.1f || t > 0.9f) continue;
                d.Add((ap - ab * t).magnitude);
            }
            if (d.Count < MinPoints) return 0f;
            d.Sort();
            int k = Mathf.Clamp(Mathf.RoundToInt(percentile * (d.Count - 1)), 0, d.Count - 1);
            return d[k];
        }

        /// <summary>Fits a flat section (a forearm, a hand) with two parallel capsules side by side: capsules from
        /// a + shift ± spread to b + shift ± spread, of <paramref name="radius"/>. From the skin points projecting into the
        /// segment's middle: the section's main axis (widest way) and, along it and across it, the given percentile of
        /// the points out from the section's middle (a little inside the skin) as half width and half thickness. The
        /// middle follows the skin, not the bone (bones run off the middle of a limb). A round section gives no spread.
        /// False with fewer than <see cref="MinPoints"/> points.</summary>
        public static bool Flat(Vector3 a, Vector3 b, IReadOnlyList<Vector3> points, out Vector3 shift, out Vector3 spread,
            out float radius, float percentile = 0.85f)
        {
            shift = spread = Vector3.zero; radius = 0f;
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 <= 1e-12f) return false;
            var axis = ab / Mathf.Sqrt(len2);
            var e1 = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var e2 = Vector3.Cross(axis, e1);
            var xs = new List<float>(); var ys = new List<float>();
            for (int i = 0; i < points.Count; i++)
            {
                var ap = points[i] - a;
                float t = Vector3.Dot(ap, ab) / len2;
                if (t < 0.1f || t > 0.9f) continue;
                xs.Add(Vector3.Dot(ap, e1)); ys.Add(Vector3.Dot(ap, e2));
            }
            int n = xs.Count;
            if (n < MinPoints) return false;
            float mx = 0f, my = 0f;
            for (int i = 0; i < n; i++) { mx += xs[i]; my += ys[i]; }
            mx /= n; my /= n;
            float sxx = 0f, syy = 0f, sxy = 0f;
            for (int i = 0; i < n; i++) { float dx = xs[i] - mx, dy = ys[i] - my; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; }
            float th = 0.5f * Mathf.Atan2(2f * sxy, sxx - syy);
            var u = e1 * Mathf.Cos(th) + e2 * Mathf.Sin(th);
            var v = Vector3.Cross(axis, u);
            var cu = new float[n]; var cv = new float[n];
            for (int i = 0; i < n; i++)
            {
                var q = e1 * xs[i] + e2 * ys[i];
                cu[i] = Vector3.Dot(q, u); cv[i] = Vector3.Dot(q, v);
            }
            Range(cu, percentile, out float midU, out float halfU);
            Range(cv, percentile, out float midV, out float halfV);
            if (halfV > halfU) { var tmp = u; u = v; v = tmp; var h = halfU; halfU = halfV; halfV = h; var m = midU; midU = midV; midV = m; }
            radius = halfV;
            spread = u * Mathf.Max(halfU - halfV, 0f);
            shift = u * midU + v * midV;
            return radius > 0f;
        }

        private static void Range(float[] c, float percentile, out float mid, out float half)
        {
            var sorted = (float[])c.Clone();
            System.Array.Sort(sorted);
            int last = sorted.Length - 1;
            float hi = sorted[Mathf.Clamp(Mathf.RoundToInt(percentile * last), 0, last)];
            float lo = sorted[Mathf.Clamp(Mathf.RoundToInt((1f - percentile) * last), 0, last)];
            mid = 0.5f * (hi + lo); half = 0.5f * (hi - lo);
        }
    }
}
