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
    }
}
