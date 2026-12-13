using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Clothing
{
    /// <summary>A garment's vertices that sit at the same place (a UV seam: one point of the fabric, split for its
    /// texture). Lifted by different triangles they would part and open the seam; they get one offset.</summary>
    public static class SeamWeld
    {
        /// <summary>Groups of two or more vertices at the same place (within 0.01 mm), in index order.</summary>
        public static int[][] Groups(Vector3[] rest)
        {
            var at = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < rest.Length; i++)
            {
                var r = rest[i] * 1e5f;
                var key = new Vector3Int(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), Mathf.RoundToInt(r.z));
                if (!at.TryGetValue(key, out var l)) at[key] = l = new List<int>();
                l.Add(i);
            }
            var g = new List<int[]>();
            foreach (var l in at.Values) if (l.Count > 1) g.Add(l.ToArray());
            g.Sort((a, b) => a[0].CompareTo(b[0]));
            return g.ToArray();
        }

        /// <summary>Each group's vertices take the mean of their offsets.</summary>
        public static void Average(int[][] groups, Vector3[] offset)
        {
            foreach (var g in groups)
            {
                var m = Vector3.zero;
                foreach (int i in g) m += offset[i];
                m /= g.Length;
                foreach (int i in g) offset[i] = m;
            }
        }
    }
}
