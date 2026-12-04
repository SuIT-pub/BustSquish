using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Ties the vertices of a mesh that sits on the skin (nipples, later clothing) to the nearest body region
    /// vertex, so they take over that vertex's offset and stay attached.</summary>
    public static class NearestMap
    {
        public static void Build(Vector3[] points, Vector3[] targets, int[] map)
        {
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                int best = 0;
                float bestD = float.MaxValue;
                for (int j = 0; j < targets.Length; j++)
                {
                    float dx = targets[j].x - p.x, dy = targets[j].y - p.y, dz = targets[j].z - p.z;
                    float d = dx * dx + dy * dy + dz * dz;
                    if (d < bestD) { bestD = d; best = j; }
                }
                map[i] = best;
            }
        }

        public static void Apply(int[] map, Vector3[] targetOffsets, Vector3[] into)
        {
            for (int i = 0; i < map.Length; i++) into[i] = targetOffsets[map[i]];
        }
    }
}
