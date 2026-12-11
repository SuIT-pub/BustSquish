using System.Collections.Generic;
using UnityEngine;

namespace BustSquish.Clothing
{
    /// <summary>A garment's vertices near the breast, each bound at rest to the body region under it: up to three nearest
    /// skin points (inverse-distance weights) and its height above the skin along their normal. Each frame a bound vertex
    /// takes the skin's offset, faded with its height, so fabric on the skin follows the dent and a string spanning the
    /// cleavage is not dragged along by one breast.</summary>
    public sealed class GarmentBinding
    {
        /// <summary>Up to this height (world units: 5 mm) a vertex follows the skin fully and counts as covering it.</summary>
        public const float OnSkin = 0.05f;
        private const int K = 3;

        private readonly int[] _skin;     // K per vertex, -1 = none
        private readonly float[] _w;      // K per vertex
        private readonly float[] _height;
        private readonly float[] _fade;
        private readonly float _reach;

        public int Count => _height.Length;
        public bool IsBound(int i) => _skin[i * K] >= 0;
        public float Height(int i) => _height[i];

        private GarmentBinding(int n, float reach)
        {
            _skin = new int[n * K];
            _w = new float[n * K];
            _height = new float[n];
            _fade = new float[n];
            _reach = reach;
            for (int i = 0; i < _skin.Length; i++) _skin[i] = -1;
        }

        /// <summary>Follow share at a height above the skin: 1 up to <see cref="OnSkin"/>, smoothstep down to 0 at the reach.</summary>
        public static float Fade(float height, float reach = 0.4f)
        {
            if (height <= OnSkin) return 1f;
            if (height >= reach) return 0f;
            float t = (height - OnSkin) / (reach - OnSkin);
            return 1f - t * t * (3f - 2f * t);
        }

        /// <param name="garmentPos">World positions at rest of the candidate garment vertices.</param>
        /// <param name="skinPos">World positions at rest of the body region.</param>
        /// <param name="skinNrm">Their outward normals.</param>
        /// <param name="reach">Vertices farther than this from every skin point stay unbound.</param>
        public static GarmentBinding Bind(Vector3[] garmentPos, Vector3[] skinPos, Vector3[] skinNrm, float reach)
        {
            var b = new GarmentBinding(garmentPos.Length, reach);
            var grid = new Dictionary<long, List<int>>();
            float cell = reach;
            long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
            int C(float v) => Mathf.FloorToInt(v / cell);
            for (int s = 0; s < skinPos.Length; s++)
            {
                long k = Key(C(skinPos[s].x), C(skinPos[s].y), C(skinPos[s].z));
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                l.Add(s);
            }
            var bestI = new int[K]; var bestD = new float[K];
            float r2 = reach * reach;
            for (int i = 0; i < garmentPos.Length; i++)
            {
                var g = garmentPos[i];
                for (int k = 0; k < K; k++) { bestI[k] = -1; bestD[k] = float.MaxValue; }
                int cx = C(g.x), cy = C(g.y), cz = C(g.z);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!grid.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out var l)) continue;
                            foreach (int s in l)
                            {
                                float d = (skinPos[s] - g).sqrMagnitude;
                                if (d > r2 || d >= bestD[K - 1]) continue;
                                int at = K - 1;
                                while (at > 0 && bestD[at - 1] > d) { bestD[at] = bestD[at - 1]; bestI[at] = bestI[at - 1]; at--; }
                                bestD[at] = d; bestI[at] = s;
                            }
                        }
                if (bestI[0] < 0) continue;
                float sum = 0f;
                for (int k = 0; k < K; k++) if (bestI[k] >= 0) sum += 1f / (Mathf.Sqrt(bestD[k]) + 1e-4f);
                Vector3 p = Vector3.zero, n = Vector3.zero;
                for (int k = 0; k < K; k++)
                {
                    if (bestI[k] < 0) continue;
                    float w = 1f / (Mathf.Sqrt(bestD[k]) + 1e-4f) / sum;
                    b._skin[i * K + k] = bestI[k]; b._w[i * K + k] = w;
                    p += skinPos[bestI[k]] * w; n += skinNrm[bestI[k]] * w;
                }
                b._height[i] = Vector3.Dot(g - p, n.normalized);
                b._fade[i] = Fade(b._height[i], reach);
            }
            return b;
        }

        /// <summary>Per bound vertex: the weighted skin offset, faded with its height; unbound: zero.</summary>
        public void Follow(Vector3[] skinOffset, Vector3[] outOffset)
        {
            for (int i = 0; i < _height.Length; i++)
            {
                if (_skin[i * K] < 0) { outOffset[i] = Vector3.zero; continue; }
                // Scalar (Unity's Mono calls every Vector3 operator): the same operations in the same order.
                float ox = 0f, oy = 0f, oz = 0f;
                for (int k = 0; k < K; k++)
                {
                    int s = _skin[i * K + k];
                    if (s < 0) continue;
                    var so = skinOffset[s]; float w = _w[i * K + k];
                    ox += so.x * w; oy += so.y * w; oz += so.z * w;
                }
                float f = _fade[i];
                outOffset[i] = new Vector3(ox * f, oy * f, oz * f);
            }
        }

        /// <summary>Marks the skin points that fabric lies on (a bound vertex at most <see cref="OnSkin"/> above them).</summary>
        public void Covered(bool[] outPerSkinVertex)
        {
            for (int i = 0; i < _height.Length; i++)
            {
                if (_skin[i * K] < 0 || _height[i] > OnSkin) continue;
                for (int k = 0; k < K; k++) { int s = _skin[i * K + k]; if (s >= 0) outPerSkinVertex[s] = true; }
            }
        }

        /// <summary>The weighted skin point (as given, e.g. dented) and normal under vertex <paramref name="i"/>.</summary>
        public void SkinUnder(int i, Vector3[] skinPos, Vector3[] skinNrm, out Vector3 point, out Vector3 normal)
        {
            float px = 0f, py = 0f, pz = 0f, nx = 0f, ny = 0f, nz = 0f;
            for (int k = 0; k < K; k++)
            {
                int s = _skin[i * K + k];
                if (s < 0) continue;
                float w = _w[i * K + k];
                var sp = skinPos[s]; var sn = skinNrm[s];
                px += sp.x * w; py += sp.y * w; pz += sp.z * w;
                nx += sn.x * w; ny += sn.y * w; nz += sn.z * w;
            }
            point = new Vector3(px, py, pz);
            normal = new Vector3(nx, ny, nz);
            normal = nx * nx + ny * ny + nz * nz > 1e-12f ? normal.normalized : Vector3.zero;
        }

        /// <summary>Least height above the (dented) skin vertex <paramref name="i"/> keeps: its height at rest, at most the
        /// gap. Fabric inside the skin at rest (a sloppy mod) keeps that depth: not made worse, not fixed.</summary>
        public float Least(int i, float gap) => _height[i] < gap ? _height[i] : gap;

        /// <summary>Like <see cref="Least"/>, but with the height vertex <paramref name="i"/> has in the pose now: how high the
        /// game draws it (<paramref name="garmentRestNow"/>) above the undented skin (<paramref name="skinRestNow"/>), at
        /// most the gap. The garment and the body hang on their bones differently, so that height changes with the pose: the
        /// height at the bind would lift (or lower) the fabric in every other pose.</summary>
        public float LeastNow(int i, Vector3 garmentRestNow, Vector3[] skinRestNow, Vector3[] skinNrm, float gap)
        {
            SkinUnder(i, skinRestNow, skinNrm, out var point, out var normal);
            if (normal == Vector3.zero) return Least(i, gap);
            float h = Vector3.Dot(garmentRestNow - point, normal);
            return h < gap ? h : gap;
        }

        /// <summary><paramref name="p"/> lifted along the skin normal until it is at least <paramref name="least"/> above
        /// the skin point; <paramref name="below"/> is how far it was lifted.</summary>
        public static Vector3 KeepAbove(Vector3 p, Vector3 skinPoint, Vector3 skinNormal, float least, out float below)
        {
            float h = Vector3.Dot(p - skinPoint, skinNormal);
            below = h < least ? least - h : 0f;
            return below > 0f ? p + skinNormal * below : p;
        }

        /// <summary>The skin points vertex <paramref name="i"/> is bound to (-1 = none) and their weights.</summary>
        public int SkinIndex(int i, int k) => _skin[i * K + k];
        public float SkinWeight(int i, int k) => _w[i * K + k];
        public const int PerVertex = K;
    }
}
