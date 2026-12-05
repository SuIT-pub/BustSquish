using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>How hard, and in which direction, the contacts push each breast as a whole.</summary>
    public static class BreastPush
    {
        /// <summary>Area-weighted sum (push × area) per side: more skin in contact pushes harder.</summary>
        public static void Sum(Vector3[] rawPushPerGroup, float[] areaPerGroup, byte[] sidePerGroup, out Vector3 left, out Vector3 right) =>
            Sum(rawPushPerGroup, areaPerGroup, sidePerGroup, null, out left, out right);

        /// <param name="followPerGroup">How much each group follows the breast bones (bust weight); a press where the skin
        /// does not follow the breast (the fold under it) cannot move the breast. Null = 1.</param>
        public static void Sum(Vector3[] rawPushPerGroup, float[] areaPerGroup, byte[] sidePerGroup, float[]? followPerGroup, out Vector3 left, out Vector3 right)
        {
            float lx = 0f, ly = 0f, lz = 0f, rx = 0f, ry = 0f, rz = 0f;
            for (int g = 0; g < rawPushPerGroup.Length; g++)
            {
                var v = rawPushPerGroup[g];
                if (v.x == 0f && v.y == 0f && v.z == 0f) continue;
                float a = areaPerGroup[g] * (followPerGroup != null ? followPerGroup[g] : 1f);
                if (sidePerGroup[g] == 0) { lx += v.x * a; ly += v.y * a; lz += v.z * a; }
                else { rx += v.x * a; ry += v.y * a; rz += v.z * a; }
            }
            left = new Vector3(lx, ly, lz);
            right = new Vector3(rx, ry, rz);
        }

        /// <summary>Highest share of the depth the breast may take by moving (keeps the force finite at Give way 1).</summary>
        public const float MaxGiveWay = 0.95f;

        /// <summary>How deep the contacts sit in each breast, as one vector per side: the depth-weighted mean of the
        /// pushes (deep contacts dominate). Unlike <see cref="Sum"/> it does not grow with the contact area, so the
        /// force loop has the same gain for a fingertip and a forearm. Each push counts with the share f the skin follows
        /// the breast (an arm on the flank barely moves it).</summary>
        /// <param name="followPerGroup">How much each group follows the breast bones; null = 1.</param>
        public static void Depth(Vector3[] rawPushPerGroup, float[] areaPerGroup, byte[] sidePerGroup, float[]? followPerGroup,
            out Vector3 left, out Vector3 right)
        {
            Vector3 sl = Vector3.zero, sr = Vector3.zero;
            float wl = 0f, wr = 0f;
            for (int g = 0; g < rawPushPerGroup.Length; g++)
            {
                var v = rawPushPerGroup[g];
                if (v.x == 0f && v.y == 0f && v.z == 0f) continue;
                if (!Weigh(v, areaPerGroup[g], followPerGroup != null ? followPerGroup[g] : 1f, out var wv, out float w)) continue;
                if (sidePerGroup[g] == 0) { sl += wv; wl += w; } else { sr += wv; wr += w; }
            }
            left = wl > 0f ? sl / wl : Vector3.zero;
            right = wr > 0f ? sr / wr : Vector3.zero;
        }

        /// <summary>One group's part of a depth mean (Σ weighted / Σ weight): weight = area × follow × depth, and the push
        /// counts with the share f the skin follows the breast (the rest goes into the chest).</summary>
        public static bool Weigh(Vector3 push, float area, float follow, out Vector3 weighted, out float weight)
        {
            weight = area * follow * push.magnitude;
            weighted = weight > 0f ? push * (follow * weight) : Vector3.zero;
            return weight > 0f;
        }

        /// <summary>How the breast moves on the chest wall (unit <paramref name="wallNormal"/>, pointing out of the chest
        /// at the breast's base): it slides along the wall freely, cannot go into it, and its attachment holds it from
        /// coming off it (only <paramref name="outShare"/> of that part is left). An arm behind the side of the breast
        /// pushes it toward the middle rather than forward.</summary>
        public static Vector3 AlongChestWall(Vector3 v, Vector3 wallNormal, float outShare)
        {
            float d = Vector3.Dot(v, wallNormal);
            var along = v - wallNormal * d;
            return d > 0f ? along + wallNormal * (d * outShare) : along;
        }

        /// <summary>Force that makes the breast (spring <paramref name="k"/>: force per unit of movement) take the share
        /// <paramref name="giveWay"/> of the contact depth by moving; the rest stays as dent. <paramref name="residual"/>
        /// is the depth still left after the breast moved.</summary>
        public static float TargetForce(float residual, float giveWay, float k)
        {
            float g = Mathf.Clamp(giveWay, 0f, MaxGiveWay);
            return residual * k * g / (1f - g);
        }

        /// <summary>Easing speed for the force while in contact: the set speed at Give way 0.5, slower for higher Give way,
        /// so that loop gain × speed (the loop's bandwidth) stays the same and a high Give way cannot ring.</summary>
        public static float LoopSpeed(float forceSpeed, float giveWay)
        {
            float g = Mathf.Clamp(giveWay, 0f, MaxGiveWay);
            float gain = g / (1f - g);
            return forceSpeed * 2f / (1f + gain);
        }

        public static Vector3 TargetForce(Vector3 residual, float giveWay, float k)
        {
            float g = Mathf.Clamp(giveWay, 0f, MaxGiveWay);
            return residual * (k * g / (1f - g));
        }

        /// <summary>Per weld group, from the group's representative region vertex.</summary>
        public static float[] GroupValues(RegionTopology t, float[] perRegionVertex)
        {
            var s = new float[t.GroupCount];
            for (int g = 0; g < s.Length; g++) s[g] = perRegionVertex[t.Rep[g]];
            return s;
        }

        /// <summary>Side per weld group, from the group's representative region vertex.</summary>
        public static byte[] GroupSides(RegionTopology t, byte[] sidePerRegionVertex)
        {
            var s = new byte[t.GroupCount];
            for (int g = 0; g < s.Length; g++) s[g] = sidePerRegionVertex[t.Rep[g]];
            return s;
        }
    }
}
