using System.Collections.Generic;

namespace BustSquish.Core
{
    /// <summary>The breast region of a mesh: bust-weighted vertices plus a one-ring halo that never moves.</summary>
    public sealed class RegionResult
    {
        /// <summary>Mesh vertex indices: bust vertices first, then the halo.</summary>
        public int[] Vertices = new int[0];
        /// <summary>Per region vertex: how far it may move, smoothstep(0.05, 0.35, bust weight); halo = 0.</summary>
        public float[] Mask = new float[0];
        /// <summary>Per region vertex: 0 = left breast, 1 = right breast.</summary>
        public byte[] Side = new byte[0];
        /// <summary>Per region vertex: summed weight on the cf_J_Mune* bones, i.e. how much it follows the breast; halo = 0.</summary>
        public float[] BustWeight = new float[0];
    }

    public static class RegionSelect
    {
        public const float MinBustWeight = 0.05f;
        public const float FullBustWeight = 0.35f;

        /// <param name="boneIdx">4 bone indices per vertex.</param>
        /// <param name="boneW">4 weights per vertex.</param>
        /// <param name="isBust">Per bone: a cf_J_Mune* bone.</param>
        /// <param name="isLeft">Per bone: on the left side (_L).</param>
        public static RegionResult Select(int vertexCount, int[] boneIdx, float[] boneW, bool[] isBust, bool[] isLeft, int[] triangles)
        {
            var bust = new float[vertexCount];
            var left = new float[vertexCount];
            var right = new float[vertexCount];
            for (int v = 0; v < vertexCount; v++)
            {
                for (int k = 0; k < 4; k++)
                {
                    int b = boneIdx[v * 4 + k];
                    float w = boneW[v * 4 + k];
                    if (w <= 0f || b < 0 || b >= isBust.Length || !isBust[b]) continue;
                    bust[v] += w;
                    if (isLeft[b]) left[v] += w; else right[v] += w;
                }
            }

            var inRegion = new bool[vertexCount];
            var verts = new List<int>();
            for (int v = 0; v < vertexCount; v++)
                if (bust[v] >= MinBustWeight) { inRegion[v] = true; verts.Add(v); }
            int bustCount = verts.Count;

            // Halo: every vertex sharing a triangle with a bust vertex.
            var haloSide = new Dictionary<int, byte>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                int seed = bust[a] >= MinBustWeight ? a
                    : bust[b] >= MinBustWeight ? b
                    : bust[c] >= MinBustWeight ? c : -1;
                if (seed < 0) continue;
                byte side = right[seed] > left[seed] ? (byte)1 : (byte)0;
                foreach (int v in new[] { a, b, c })
                {
                    if (inRegion[v]) continue;
                    inRegion[v] = true;
                    verts.Add(v);
                    haloSide[v] = side;
                }
            }

            var result = new RegionResult
            {
                Vertices = verts.ToArray(),
                Mask = new float[verts.Count],
                Side = new byte[verts.Count],
                BustWeight = new float[verts.Count],
            };
            for (int i = 0; i < verts.Count; i++)
            {
                int v = verts[i];
                if (i < bustCount)
                {
                    result.Mask[i] = SmoothStep(MinBustWeight, FullBustWeight, bust[v]);
                    result.BustWeight[i] = bust[v];
                    result.Side[i] = right[v] > left[v] ? (byte)1 : (byte)0;
                }
                else
                {
                    result.Side[i] = haloSide[v];
                }
            }
            return result;
        }

        public static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = (x - edge0) / (edge1 - edge0);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }
    }
}
