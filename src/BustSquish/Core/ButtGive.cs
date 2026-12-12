using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>The butt giving way: each cheek's bone (cf_J_Siri_L/R) moves along the press. The bone carries the cheek
    /// skin only weakly, so it moves depth × give way ÷ how much the pressed skin follows it; the press shrinks as the
    /// cheek moves, which settles at give way ÷ (1 + give way) of the depth taken by moving (firmer than a breast).</summary>
    public static class ButtGive
    {
        /// <summary>Below this the pressed skin barely follows the bone: moving it would take a huge bone move.</summary>
        public const float MinFollow = 0.03f;

        /// <param name="depth">How deep the contacts sit (see <see cref="BreastPush.Depth"/>), world units.</param>
        /// <param name="follow">How much the pressed skin follows the bone (see <see cref="ContactFollow"/>).</param>
        public static Vector3 Target(Vector3 depth, float follow, float giveWay, float maxMove)
        {
            if (giveWay <= 0f || follow < MinFollow) return Vector3.zero;
            var v = depth * (giveWay / follow);
            float m = v.magnitude;
            return m > maxMove ? v * (maxMove / m) : v;
        }

        /// <summary>Per side: how deep the deepest contact sits, along the pushes' mean direction (a hand presses the
        /// cheek by its deepest point; the mean over all touched skin is far shallower).</summary>
        public static void Deepest(Vector3[] rawPush, byte[] side, out Vector3 left, out Vector3 right)
        {
            Vector3 sl = Vector3.zero, sr = Vector3.zero;
            float ml = 0f, mr = 0f;
            for (int g = 0; g < rawPush.Length; g++)
            {
                var v = rawPush[g];
                float m = v.magnitude;
                if (m <= 0f) continue;
                if (side[g] == 0) { sl += v; if (m > ml) ml = m; } else { sr += v; if (m > mr) mr = m; }
            }
            left = sl.sqrMagnitude > 0f ? sl.normalized * ml : Vector3.zero;
            right = sr.sqrMagnitude > 0f ? sr.normalized * mr : Vector3.zero;
        }

        /// <summary>Per side: the mean follow of the pressed groups, weighted by push depth × area.</summary>
        public static void ContactFollow(Vector3[] rawPush, float[] area, byte[] side, float[] follow, out float left, out float right)
        {
            float sl = 0f, wl = 0f, sr = 0f, wr = 0f;
            for (int g = 0; g < rawPush.Length; g++)
            {
                float w = rawPush[g].magnitude * area[g];
                if (w <= 0f) continue;
                if (side[g] == 0) { sl += w * follow[g]; wl += w; } else { sr += w * follow[g]; wr += w; }
            }
            left = wl > 0f ? sl / wl : 0f;
            right = wr > 0f ? sr / wr : 0f;
        }

        /// <summary>How deep the press would sit in the unmoved cheek: the depth now plus what the move took away (the skin
        /// moved by follow × move along the press). The target from it does not chase its own move.</summary>
        public static Vector3 Unmoved(Vector3 depthNow, Vector3 move, float follow)
        {
            float m = depthNow.magnitude;
            if (m <= 0f) return Vector3.zero;
            var dir = depthNow / m;
            return dir * (m + follow * Mathf.Max(0f, Vector3.Dot(move, dir)));
        }

        /// <summary>Keeps the target while a new one differs by less than <paramref name="deadBand"/>, so a cheek at rest
        /// stays put instead of following every small change of the contact.</summary>
        public static Vector3 Hold(Vector3 target, Vector3 next, float deadBand)
            => (next - target).sqrMagnitude < deadBand * deadBand ? target : next;

        /// <summary>Moves towards the target with speed per second (exponential, never past it).</summary>
        public static Vector3 Ease(Vector3 now, Vector3 target, float dt, float speed)
            => now + (target - now) * (1f - Mathf.Exp(-speed * Mathf.Max(dt, 0f)));
    }
}
