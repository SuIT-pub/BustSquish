using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BustSquish.Tests
{
    internal sealed class TestMesh
    {
        public Vector3[] Pos = new Vector3[0];
        public Vector3[] Nrm = new Vector3[0];
        public int[] Tris = new int[0];
        public int[] Region = new int[0];
        public float[] Mask = new float[0];
        public byte[] Side = new byte[0];
        public Dictionary<string, Vector3> Bones = new Dictionary<string, Vector3>();
    }

    internal static class TestMeshes
    {
        /// <summary>Flat grid in the XY plane, normals +Z, vertex index = y * nx + x. With splitColumn ≥ 0 the
        /// vertices of that column are duplicated for the quads right of it (a UV seam).</summary>
        public static TestMesh Grid(int nx, int ny, float spacing, int splitColumn = -1)
        {
            var pos = new List<Vector3>();
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                    pos.Add(new Vector3(x * spacing, y * spacing, 0));
            var dup = new Dictionary<int, int>();
            if (splitColumn >= 0)
                for (int y = 0; y < ny; y++) { dup[y * nx + splitColumn] = pos.Count; pos.Add(pos[y * nx + splitColumn]); }
            var tris = new List<int>();
            for (int y = 0; y + 1 < ny; y++)
                for (int x = 0; x + 1 < nx; x++)
                {
                    int a = y * nx + x, b = a + 1, c = a + nx, d = c + 1;
                    if (x == splitColumn) { a = dup[a]; c = dup[c]; }
                    tris.AddRange(new[] { a, b, c, b, d, c });
                }
            var m = new TestMesh { Pos = pos.ToArray(), Tris = tris.ToArray() };
            m.Nrm = new Vector3[m.Pos.Length];
            for (int i = 0; i < m.Nrm.Length; i++) m.Nrm[i] = Vector3.forward;
            m.Region = new int[m.Pos.Length];
            m.Mask = new float[m.Pos.Length];
            m.Side = new byte[m.Pos.Length];
            for (int i = 0; i < m.Region.Length; i++) { m.Region[i] = i; m.Mask[i] = 1f; }
            return m;
        }

        /// <summary>The <see cref="Grid(int,int,float,int)"/> split once with <see cref="Core.Subdivision"/> (every
        /// triangle): midpoints averaged, region all vertices, mask 1. Also the vertices before the split, the parents
        /// of the added ones (pairs) and the original triangles.</summary>
        public static (TestMesh mesh, int originalCount, int[] parents, int[] originalTris) SplitGrid(int nx, int ny, float spacing)
        {
            var g = Grid(nx, ny, spacing);
            int n = g.Pos.Length;
            var plan = Core.Subdivision.Plan(new[] { g.Tris }, n, _ => true);
            var pos = new List<Vector3>(g.Pos);
            var parents = new List<int>();
            foreach (var mp in plan.Midpoints) { pos.Add((g.Pos[mp.A] + g.Pos[mp.B]) * 0.5f); parents.Add(mp.A); parents.Add(mp.B); }
            var m = new TestMesh { Pos = pos.ToArray(), Tris = plan.Triangles[0] };
            m.Nrm = new Vector3[m.Pos.Length];
            m.Region = new int[m.Pos.Length]; m.Mask = new float[m.Pos.Length]; m.Side = new byte[m.Pos.Length];
            for (int i = 0; i < m.Pos.Length; i++) { m.Nrm[i] = Vector3.forward; m.Region[i] = i; m.Mask[i] = 1f; }
            return (m, n, parents.ToArray(), g.Tris);
        }

        /// <summary>Flat grid in the XY plane with the given vertex coordinates along both axes (graded spacing allowed),
        /// normals +Z.</summary>
        public static TestMesh Grid(float[] coords)
        {
            int n = coords.Length;
            var m = Grid(n, n, 1f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    m.Pos[y * n + x] = new Vector3(coords[x], coords[y], 0);
            return m;
        }

        /// <summary>Flat disc in the XY plane around <paramref name="center"/>: a centre vertex and rings at the given radii
        /// with <paramref name="segments"/> vertices each (like a nipple and areola meshed finely in the middle), normals
        /// +Z.</summary>
        public static TestMesh Disc(Vector3 center, float[] radii, int segments)
        {
            var pos = new List<Vector3> { center };
            foreach (var r in radii)
                for (int j = 0; j < segments; j++)
                {
                    float ph = 2f * Mathf.PI * j / segments;
                    pos.Add(center + new Vector3(r * Mathf.Cos(ph), r * Mathf.Sin(ph), 0f));
                }
            var tris = new List<int>();
            for (int j = 0; j < segments; j++) tris.AddRange(new[] { 0, 1 + j, 1 + (j + 1) % segments });
            for (int i = 0; i + 1 < radii.Length; i++)
                for (int j = 0; j < segments; j++)
                {
                    int a = 1 + i * segments + j, b = 1 + i * segments + (j + 1) % segments;
                    int c = a + segments, d = b + segments;
                    tris.AddRange(new[] { a, c, b, b, c, d });
                }
            var m = new TestMesh { Pos = pos.ToArray(), Tris = tris.ToArray() };
            m.Nrm = new Vector3[m.Pos.Length];
            for (int i = 0; i < m.Nrm.Length; i++) m.Nrm[i] = Vector3.forward;
            m.Region = new int[m.Pos.Length];
            m.Mask = new float[m.Pos.Length];
            m.Side = new byte[m.Pos.Length];
            for (int i = 0; i < m.Region.Length; i++) { m.Region[i] = i; m.Mask[i] = 1f; }
            return m;
        }

        /// <summary>Upper hemisphere of radius r around the origin (pole +Z), rings × segments, normals radial.</summary>
        public static TestMesh Hemisphere(float r, int rings, int segments)
        {
            var pos = new List<Vector3> { new Vector3(0, 0, r) };
            for (int i = 1; i <= rings; i++)
            {
                float th = Mathf.PI / 2f * i / rings;
                for (int j = 0; j < segments; j++)
                {
                    float ph = 2f * Mathf.PI * j / segments;
                    pos.Add(new Vector3(r * Mathf.Sin(th) * Mathf.Cos(ph), r * Mathf.Sin(th) * Mathf.Sin(ph), r * Mathf.Cos(th)));
                }
            }
            var tris = new List<int>();
            for (int j = 0; j < segments; j++) tris.AddRange(new[] { 0, 1 + (j + 1) % segments, 1 + j });
            for (int i = 1; i < rings; i++)
                for (int j = 0; j < segments; j++)
                {
                    int a = 1 + (i - 1) * segments + j, b = 1 + (i - 1) * segments + (j + 1) % segments;
                    int c = 1 + i * segments + j, d = 1 + i * segments + (j + 1) % segments;
                    tris.AddRange(new[] { a, b, c, b, d, c });
                }
            var m = new TestMesh { Pos = pos.ToArray(), Tris = tris.ToArray() };
            m.Nrm = new Vector3[m.Pos.Length];
            m.Region = new int[m.Pos.Length];
            m.Mask = new float[m.Pos.Length];
            m.Side = new byte[m.Pos.Length];
            for (int i = 0; i < m.Pos.Length; i++)
            {
                m.Nrm[i] = m.Pos[i].normalized;
                m.Region[i] = i;
                // Outer ring pinned (mask 0), the rest free.
                m.Mask[i] = i > (rings - 1) * segments ? 0f : 1f;
            }
            return m;
        }

        /// <summary>The real HS2 body (o_body_cf of the Studio default character), exported by the dev job
        /// <c>export</c>: posed world positions (≈10 units per metre), normals, triangles, region, bust bones.</summary>
        public static TestMesh RealBody()
        {
            var path = Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "Data", "body_luna.txt");
            var m = new TestMesh();
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var tris = new List<int>();
            var reg = new List<int>(); var mask = new List<float>(); var side = new List<byte>();
            var inv = CultureInfo.InvariantCulture;
            foreach (var line in File.ReadLines(path))
            {
                var p = line.Split(' ');
                switch (p[0])
                {
                    case "v": pos.Add(new Vector3(float.Parse(p[1], inv), float.Parse(p[2], inv), float.Parse(p[3], inv))); break;
                    case "n": nrm.Add(new Vector3(float.Parse(p[1], inv), float.Parse(p[2], inv), float.Parse(p[3], inv))); break;
                    case "f": tris.Add(int.Parse(p[2])); tris.Add(int.Parse(p[3])); tris.Add(int.Parse(p[4])); break;
                    case "r": reg.Add(int.Parse(p[1])); mask.Add(float.Parse(p[2], inv)); side.Add(byte.Parse(p[3])); break;
                    case "b": m.Bones[p[1]] = new Vector3(float.Parse(p[2], inv), float.Parse(p[3], inv), float.Parse(p[4], inv)); break;
                }
            }
            m.Pos = pos.ToArray(); m.Nrm = nrm.ToArray(); m.Tris = tris.ToArray();
            m.Region = reg.ToArray(); m.Mask = mask.ToArray(); m.Side = side.ToArray();
            return m;
        }
    }
}
