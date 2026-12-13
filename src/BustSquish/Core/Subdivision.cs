using System;
using System.Collections.Generic;

namespace BustSquish.Core
{
    /// <summary>Splits a mesh's triangles finer where the skin should dent in detail (the butt and thighs are meshed about
    /// twice as coarse as the breasts: between spread fingers there was no vertex left to bulge). Every edge of a chosen
    /// triangle gets a midpoint; a chosen triangle becomes four, a neighbour sharing a split edge is split along it (two
    /// or three triangles), so no edge carries a vertex in its middle that one side does not use (no cracks). Old vertices
    /// keep their indices; midpoints are added after them. Winding is kept.</summary>
    public static class Subdivision
    {
        public struct Mid { public int A, B; }

        public sealed class Result
        {
            /// <summary>New vertices, in order after the old ones: each the midpoint of A and B.</summary>
            public List<Mid> Midpoints = new List<Mid>();
            /// <summary>Per submesh, its new triangle list.</summary>
            public int[][] Triangles = new int[0][];
        }

        /// <param name="submeshes">Each submesh's triangle list (indices into the vertices).</param>
        /// <param name="vertexCount">Vertices before splitting.</param>
        /// <param name="chosen">Triangle number, counted through all submeshes in order: split it into four.</param>
        /// <summary>Moves the vertices from <paramref name="from"/> on inward along their normal by <paramref name="depth"/>.
        /// A midpoint is skinned with the mean of its ends' weights, which bends it off the old surface by up to about half a
        /// millimetre in bent poses; a tight garment, fitted to the old surface, lies closer than that. Kept this far under
        /// it, the new vertices never come out where the old surface did not.</summary>
        public static void Sink(UnityEngine.Vector3[] vertices, UnityEngine.Vector3[] normals, int from, float depth)
        {
            for (int i = from; i < vertices.Length && i < normals.Length; i++)
            {
                var n = normals[i];
                float m = n.magnitude;
                if (m > 1e-9f) vertices[i] -= n * (depth / m);
            }
        }

        public static Result Plan(int[][] submeshes, int vertexCount, Func<int, bool> chosen)
        {
            var r = new Result { Triangles = new int[submeshes.Length][] };
            var mid = new Dictionary<long, int>(LongKey.Instance);
            long Key(int u, int v) => u < v ? ((long)u << 32) | (uint)v : ((long)v << 32) | (uint)u;

            // Pass 1: every edge of a chosen triangle is split.
            int t = 0;
            foreach (var tri in submeshes)
                for (int i = 0; i + 2 < tri.Length; i += 3, t++)
                {
                    if (!chosen(t)) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int u = tri[i + k], v = tri[i + (k + 1) % 3];
                        long key = Key(u, v);
                        if (mid.ContainsKey(key)) continue;
                        mid[key] = vertexCount + r.Midpoints.Count;
                        r.Midpoints.Add(new Mid { A = u, B = v });
                    }
                }

            // Pass 2: every triangle by its split edges.
            for (int s = 0; s < submeshes.Length; s++)
            {
                var tri = submeshes[s];
                var o = new List<int>(tri.Length * 2);
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    int a = tri[i], b = tri[i + 1], c = tri[i + 2];
                    int m0 = mid.TryGetValue(Key(a, b), out int x0) ? x0 : -1;
                    int m1 = mid.TryGetValue(Key(b, c), out int x1) ? x1 : -1;
                    int m2 = mid.TryGetValue(Key(c, a), out int x2) ? x2 : -1;
                    int n = (m0 >= 0 ? 1 : 0) + (m1 >= 0 ? 1 : 0) + (m2 >= 0 ? 1 : 0);
                    if (n == 0) { o.Add(a); o.Add(b); o.Add(c); continue; }
                    if (n == 3)
                    {
                        Add(o, a, m0, m2); Add(o, m0, b, m1); Add(o, m2, m1, c); Add(o, m0, m1, m2);
                        continue;
                    }
                    // Rotate the corners (v0, v1, v2; edge midpoints e0 = v0v1, e1 = v1v2, e2 = v2v0) so that with one split
                    // edge it is e0, with two the unsplit one is e2.
                    int[] v = { a, b, c }, e = { m0, m1, m2 };
                    int rot = 0;
                    if (n == 1) rot = m0 >= 0 ? 0 : m1 >= 0 ? 1 : 2;
                    else rot = m2 < 0 ? 0 : m0 < 0 ? 1 : 2;
                    int v0 = v[rot], v1 = v[(rot + 1) % 3], v2 = v[(rot + 2) % 3];
                    int e0 = e[rot], e1 = e[(rot + 1) % 3];
                    if (n == 1) { Add(o, v0, e0, v2); Add(o, e0, v1, v2); }
                    else { Add(o, e0, v1, e1); Add(o, v0, e0, e1); Add(o, v0, e1, v2); }
                }
                r.Triangles[s] = o.ToArray();
            }
            return r;
        }

        private static void Add(List<int> o, int a, int b, int c) { o.Add(a); o.Add(b); o.Add(c); }
    }
}
