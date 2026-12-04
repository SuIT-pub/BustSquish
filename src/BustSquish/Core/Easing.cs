using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Moves the shown offsets toward the solver's targets: fast while pressing in, softer on release.</summary>
    public static class Easing
    {
        public const float Epsilon = 1e-5f;

        /// <returns>True while any offset is still non-zero.</returns>
        public static bool Step(Vector3[] current, Vector3[] target, float dt, float pressSpeed, float releaseSpeed)
        {
            float press = 1f - Mathf.Exp(-pressSpeed * dt);
            float release = 1f - Mathf.Exp(-releaseSpeed * dt);
            bool active = false;
            for (int i = 0; i < current.Length; i++)
            {
                var c = current[i];
                var t = target[i];
                float k = t.sqrMagnitude > c.sqrMagnitude ? press : release;
                var n = c + (t - c) * k;
                if ((n - t).sqrMagnitude < Epsilon * Epsilon) n = t;
                current[i] = n;
                if (n.sqrMagnitude > Epsilon * Epsilon) active = true;
            }
            return active;
        }
    }
}
