using UnityEngine;

namespace BustSquish.Core
{
    /// <summary>Someone copied our dented body mesh (another plugin, the game): put the region back to rest in the copy,
    /// but only vertices still exactly as we wrote them, so that edits of whoever made the copy survive.</summary>
    public static class DentStrip
    {
        /// <returns>Number of vertices put back to rest.</returns>
        public static int Strip(Vector3[] copy, Vector3[] written, Vector3[] rest, int[] region)
        {
            if (copy.Length != written.Length || copy.Length != rest.Length) return 0;
            int n = 0;
            foreach (int v in region)
            {
                var c = copy[v];
                var w = written[v];
                if (c.x != w.x || c.y != w.y || c.z != w.z) continue;
                var r = rest[v];
                if (c.x == r.x && c.y == r.y && c.z == r.z) continue;
                copy[v] = r;
                n++;
            }
            return n;
        }
    }
}
