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

        /// <summary>Where each breast is pressed: the mean of the pressed groups' positions, weighted as in
        /// <see cref="Depth"/> (deep contacts dominate); zero for a breast without contact.</summary>
        public static void ContactPoint(Vector3[] pushPerGroup, Vector3[] groupPos, float[] areaPerGroup, byte[] sidePerGroup, float[]? followPerGroup,
            out Vector3 left, out Vector3 right)
        {
            Vector3 sl = Vector3.zero, sr = Vector3.zero;
            float wl = 0f, wr = 0f;
            for (int g = 0; g < pushPerGroup.Length; g++)
            {
                var v = pushPerGroup[g];
                if (v.x == 0f && v.y == 0f && v.z == 0f) continue;
                if (!Weigh(v, areaPerGroup[g], followPerGroup != null ? followPerGroup[g] : 1f, out _, out float w)) continue;
                if (sidePerGroup[g] == 0) { sl += groupPos[g] * w; wl += w; } else { sr += groupPos[g] * w; wr += w; }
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

        /// <summary>Per group, the push the breast gives way to (for <see cref="Depth"/>): as deep as the raw push, but for
        /// a collider deep in the breast (from half its thickness on) the way from the collider to the breast's middle
        /// (across a capsule's axis, or from its end), blended in from a touch. Most of a breast lies on one side of an
        /// arm through it and the breast moves to that side: up onto a forearm under it. (The nearest ways out of an arm
        /// deep in the lower half lead down, and the breast was pulled down and back into the chest.)</summary>
        /// <param name="rawShapePerGroup">Index into <paramref name="shapes"/> of the shape that gave the push, −1 none.</param>
        /// <param name="followPerGroup">How much each group follows the breast bones (its weight in the middle); null = 1.</param>
        public static void GiveWay(Vector3[] rawPushPerGroup, int[] rawShapePerGroup, System.Collections.Generic.IReadOnlyList<Shape> shapes,
            Vector3[] groupPos, float[] areaPerGroup, byte[] sidePerGroup, Vector3[] result, float[]? followPerGroup = null)
        {
            Vector3 c0 = Vector3.zero, c1 = Vector3.zero;
            float w0 = 0f, w1 = 0f;
            for (int g = 0; g < groupPos.Length; g++)
            {
                float w = areaPerGroup[g] * (followPerGroup != null ? followPerGroup[g] : 1f);
                if (sidePerGroup[g] == 0) { c0 += groupPos[g] * w; w0 += w; } else { c1 += groupPos[g] * w; w1 += w; }
            }
            if (w0 > 0f) c0 /= w0;
            if (w1 > 0f) c1 /= w1;
            for (int g = 0; g < result.Length; g++)
            {
                var v = rawPushPerGroup[g];
                int s = rawShapePerGroup[g];
                result[g] = v;
                if ((v.x == 0f && v.y == 0f && v.z == 0f) || s < 0 || s >= shapes.Count) continue;
                var shape = shapes[s];
                float depth = v.magnitude, th = shape.Thickness;
                float deep = th > 0f ? Mathf.Clamp01(depth / (0.5f * th)) : 0f;
                if (deep <= 0f) continue;
                var mass = MassWay(shape, sidePerGroup[g] == 0 ? c0 : c1);
                if (mass == Vector3.zero) continue;
                var d = (v / depth) * (1f - deep) + mass * deep;
                if (d.sqrMagnitude < 1e-12f) continue;
                result[g] = d.normalized * depth;
            }
        }

        /// <summary>Unit way from <paramref name="shape"/> to <paramref name="middle"/>: across a capsule's axis (from its
        /// nearest end where the middle lies beyond one), else from the middle of its bounds; zero if they coincide.</summary>
        public static Vector3 MassWay(Shape shape, Vector3 middle)
        {
            Vector3 d;
            if (shape is GrownShape grown) shape = grown.Inner;
            if (shape is SharedShape shared) shape = shared.Inner;
            if (shape is CapsuleShape cap)
            {
                var ab = cap.B - cap.A;
                float l2 = ab.sqrMagnitude;
                float u = l2 > 1e-12f ? Mathf.Clamp01(Vector3.Dot(middle - cap.A, ab) / l2) : 0f;
                d = middle - (cap.A + ab * u);
            }
            else { var b = shape.Bounds; d = middle - 0.5f * (b.Min + b.Max); }
            return d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.zero;
        }

        /// <summary>The two breasts as bodies that cannot pass into each other. <paramref name="left"/> and
        /// <paramref name="right"/> are what each breast is to give way (force units); <paramref name="inL"/> and
        /// <paramref name="inR"/> unit ways from each towards the other; <paramref name="room"/> the gap between them
        /// (same units). Where both together would move into each other further than the room, they meet: each gives
        /// back half the excess along its way in (two equal springs pressed together), so one pushed into the other
        /// takes it along and two pushed together stop where they meet. The other ways stay.</summary>
        public static void BreastsMeet(ref Vector3 left, ref Vector3 right, Vector3 inL, Vector3 inR, float room)
        {
            if (inL == Vector3.zero || inR == Vector3.zero) return;
            float over = Vector3.Dot(left, inL) + Vector3.Dot(right, inR) - Mathf.Max(room, 0f);
            if (over <= 0f) return;
            left -= inL * (0.5f * over);
            right -= inR * (0.5f * over);
        }

        /// <summary>Gap between the two breasts along unit <paramref name="across"/> (from the left breast to the right):
        /// from the innermost left to the innermost right breast tissue (groups following the breast at least half;
        /// the cleavage skin between them does not count); 0 where they touch or overlap.</summary>
        public static float Room(Vector3[] groupPos, byte[] sidePerGroup, float[] followPerGroup, Vector3 across) =>
            Room(groupPos, sidePerGroup, followPerGroup, across, out _, out _);

        /// <param name="innerL">The innermost group of the left breast (−1 none), <paramref name="innerR"/> of the right.</param>
        public static float Room(Vector3[] groupPos, byte[] sidePerGroup, float[] followPerGroup, Vector3 across, out int innerL, out int innerR)
        {
            float maxL = float.NegativeInfinity, minR = float.PositiveInfinity;
            innerL = innerR = -1;
            for (int g = 0; g < groupPos.Length; g++)
            {
                if (followPerGroup[g] < 0.5f) continue;
                float d = Vector3.Dot(groupPos[g], across);
                if (sidePerGroup[g] == 0) { if (d > maxL) { maxL = d; innerL = g; } }
                else if (d < minR) { minR = d; innerR = g; }
            }
            if (float.IsInfinity(maxL) || float.IsInfinity(minR)) return 0f;
            return Mathf.Max(minR - maxL, 0f);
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
