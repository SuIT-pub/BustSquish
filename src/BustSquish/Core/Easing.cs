using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Moves the shown offsets toward the solver's targets: fast while pressing in, softer on release.</summary>
    public static class Easing
    {
        public const float Epsilon = 1e-5f;

        /// <returns>True while any offset is still non-zero.</returns>
        public static bool Step(Vector3[] current, Vector3[] target, float dt, float pressSpeed, float releaseSpeed) =>
            Step(current, target, dt, pressSpeed, releaseSpeed, out _);

        /// <param name="settled">True when every offset already equalled its target (nothing changed).</param>
        /// <returns>True while any offset is still non-zero.</returns>
        public static bool Step(Vector3[] current, Vector3[] target, float dt, float pressSpeed, float releaseSpeed, out bool settled)
        {
            settled = true;
            float press = 1f - Mathf.Exp(-pressSpeed * dt);
            float release = 1f - Mathf.Exp(-releaseSpeed * dt);
            const float eps2 = Epsilon * Epsilon;
            bool active = false;
            for (int i = 0; i < current.Length; i++)
            {
                var c = current[i];
                var t = target[i];
                if (c.x == t.x && c.y == t.y && c.z == t.z)
                {
                    if (c.x != 0f || c.y != 0f || c.z != 0f) active = true;
                    continue;
                }
                settled = false;
                float k = t.x * t.x + t.y * t.y + t.z * t.z > c.x * c.x + c.y * c.y + c.z * c.z ? press : release;
                float nx = c.x + (t.x - c.x) * k, ny = c.y + (t.y - c.y) * k, nz = c.z + (t.z - c.z) * k;
                float ex = nx - t.x, ey = ny - t.y, ez = nz - t.z;
                if (ex * ex + ey * ey + ez * ez < eps2) { nx = t.x; ny = t.y; nz = t.z; }
                current[i] = new Vector3(nx, ny, nz);
                if (nx * nx + ny * ny + nz * nz > eps2) active = true;
            }
            return active;
        }
    }
}
