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

        /// <summary>Whether someone else wrote a new shape into the mesh: a vertex that is neither as we last wrote it nor
        /// our rest (writing our rest again, as a plugin re-applying the shape we took over does, is no new shape).</summary>
        public static bool NewShape(System.Collections.Generic.List<Vector3> now, Vector3[] written, Vector3[] rest)
        {
            if (now.Count != written.Length || now.Count != rest.Length) return true;
            for (int v = 0; v < written.Length; v++)
            {
                var c = now[v]; var w = written[v]; var r = rest[v];
                if (c.x == w.x && c.y == w.y && c.z == w.z) continue;
                if (c.x == r.x && c.y == r.y && c.z == r.z) continue;
                return true;
            }
            return false;
        }
    }
}
