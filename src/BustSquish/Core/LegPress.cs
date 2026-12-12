using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Which legs press which thigh: a leg never presses its own thigh (it is that thigh); a character's other
    /// leg only with "Legs press each other"; another character's legs always.</summary>
    public static class LegPress
    {
        /// <param name="sameCharacter">The leg belongs to the character whose thigh it is.</param>
        /// <param name="legSide">0 left, 1 right leg.</param>
        /// <param name="areaSide">0 left, 1 right thigh.</param>
        public static bool Presses(bool sameCharacter, int legSide, int areaSide, bool legsPressEachOther)
            => !sameCharacter || (legsPressEachOther && legSide != areaSide);

        /// <summary>Whether two capsules (segment a0–a1 radius ra, b0–b1 radius rb) touch or come within
        /// <paramref name="margin"/>: her other leg only presses a thigh it actually reaches.</summary>
        public static bool Near(Vector3 a0, Vector3 a1, float ra, Vector3 b0, Vector3 b1, float rb, float margin)
        {
            float r = ra + rb + margin;
            return SegmentDistanceSq(a0, a1, b0, b1) <= r * r;
        }

        /// <summary>Squared distance between two segments (closest points, clamped).</summary>
        public static float SegmentDistanceSq(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-12f && e <= 1e-12f) return r.sqrMagnitude;
            if (a <= 1e-12f) { s = 0f; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-12f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), den = a * e - b * b;
                    s = den > 1e-12f ? Mathf.Clamp01((b * f - c * e) / den) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            return ((p1 + d1 * s) - (p2 + d2 * t)).sqrMagnitude;
        }
    }
}
