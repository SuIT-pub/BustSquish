using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>How hard, and in which direction, the contacts push each breast as a whole.</summary>
    public static class BreastPush
    {
        /// <summary>Area-weighted sum (push × area) per side: more skin in contact pushes harder.</summary>
        public static void Sum(Vector3[] rawPushPerGroup, float[] areaPerGroup, byte[] sidePerGroup, out Vector3 left, out Vector3 right)
        {
            float lx = 0f, ly = 0f, lz = 0f, rx = 0f, ry = 0f, rz = 0f;
            for (int g = 0; g < rawPushPerGroup.Length; g++)
            {
                var v = rawPushPerGroup[g];
                if (v.x == 0f && v.y == 0f && v.z == 0f) continue;
                float a = areaPerGroup[g];
                if (sidePerGroup[g] == 0) { lx += v.x * a; ly += v.y * a; lz += v.z * a; }
                else { rx += v.x * a; ry += v.y * a; rz += v.z * a; }
            }
            left = new Vector3(lx, ly, lz);
            right = new Vector3(rx, ry, rz);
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
