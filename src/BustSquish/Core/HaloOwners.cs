using System.Collections.Generic;

namespace BustSquish.Core
{
    /// <summary>Which region vertices each section of a shared mesh writes: its core, plus halo vertices in no section's core;
    /// such a halo vertex in several sections is written by the first only (two areas writing it would fight over its
    /// normal every frame).</summary>
    public static class HaloOwners
    {
        /// <param name="regions">Per section, its region's mesh vertices (core first).</param>
        /// <param name="cores">Per section, how many of them are core.</param>
        /// <returns>Per section, the region indices it writes.</returns>
        public static int[][] Writable(IReadOnlyList<int[]> regions, IReadOnlyList<int> cores)
        {
            var owned = new HashSet<int>();
            for (int s = 0; s < regions.Count; s++) for (int i = 0; i < cores[s]; i++) owned.Add(regions[s][i]);
            var claimed = new HashSet<int>();
            var w = new int[regions.Count][];
            for (int s = 0; s < regions.Count; s++)
            {
                var l = new List<int>(regions[s].Length);
                for (int i = 0; i < regions[s].Length; i++)
                {
                    int v = regions[s][i];
                    if (i < cores[s] || (!owned.Contains(v) && claimed.Add(v))) l.Add(i);
                }
                w[s] = l.ToArray();
            }
            return w;
        }
    }
}
