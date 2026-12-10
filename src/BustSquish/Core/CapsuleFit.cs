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

        /// <summary>Most a sleeve or glove grows an arm capsule (world units: 20 mm); a wide sleeve hangs loose, it does
        /// not press as a thick arm.</summary>
        public const float MaxClothThickness = 0.2f;

        /// <summary>How far fabric on a limb segment (a sleeve, a glove) lies out from its skin: the median distance of the
        /// fabric's points from segment ab less that of the skin's (both only where they project into its middle,
        /// t 0.1..0.9), at most <see cref="MaxClothThickness"/>. Nothing if the fabric covers less than half of the middle
        /// (a short sleeve's end on the upper arm) or lies on the skin.</summary>
        public static float ClothThickness(Vector3 a, Vector3 b, IReadOnlyList<Vector3> skin, IReadOnlyList<Vector3> cloth) =>
            Covers(a, b, cloth) ? ClothThickness(a, b, Radius(a, b, skin, 0.5f), cloth) : 0f;

        /// <summary>As above, with the skin's median distance from ab given (measured once, it does not change with the pose);
        /// the fabric's coverage is not checked here.</summary>
        public static float ClothThickness(Vector3 a, Vector3 b, float skinMedian, IReadOnlyList<Vector3> cloth)
        {
            float c2 = Radius(a, b, cloth, 0.5f);
            if (skinMedian <= 0f || c2 <= skinMedian) return 0f;
            return Mathf.Min(c2 - skinMedian, MaxClothThickness);
        }

        /// <summary>Whether fabric points cover at least half of segment ab's middle (t 0.1..0.9, in eighths).</summary>
        public static bool Covers(Vector3 a, Vector3 b, IReadOnlyList<Vector3> cloth)
        {
            const int Bins = 8;
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 <= 1e-12f) return false;
            var count = new int[Bins];
            int inMiddle = 0;
            for (int i = 0; i < cloth.Count; i++)
            {
                float t = Vector3.Dot(cloth[i] - a, ab) / len2;
                if (t < 0.1f || t > 0.9f) continue;
                count[Mathf.Min(Bins - 1, (int)((t - 0.1f) / 0.8f * Bins))]++;
                inMiddle++;
            }
            int covered = 0;
            foreach (int c in count) if (c >= 2) covered++;
            return inMiddle >= MinPoints && covered >= Bins / 2;
        }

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
