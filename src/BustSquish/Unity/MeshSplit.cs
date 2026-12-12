using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Splits the body mesh finer over the butt and thighs (see <see cref="Subdivision"/>): new vertices are the
    /// midpoints of their edges, with averaged weights, normals, UVs and blend shapes, so the body looks the same at rest.</summary>
    internal static class MeshSplit
    {
        /// <summary>Spike switch (dev): off by default.</summary>
        public static bool Enabled;

        /// <summary>Least weight on the butt and thigh bones for a vertex to count as theirs.</summary>
        private const float MinWeight = 0.3f;

        private static bool AreaBone(string n) =>
            n.StartsWith("cf_J_Siri_s", System.StringComparison.Ordinal) || n.StartsWith("cf_J_LegUp0", System.StringComparison.Ordinal)
            || n.StartsWith("cf_J_LegUpDam_s", System.StringComparison.Ordinal);

        /// <summary>A triangle is split when its longest edge is this many times the breasts' median longest edge.</summary>
        private const float Coarser = 1.4f;

        private static float On(BoneWeight w, bool[] bone) =>
            (bone[w.boneIndex0] ? w.weight0 : 0f) + (bone[w.boneIndex1] ? w.weight1 : 0f) + (bone[w.boneIndex2] ? w.weight2 : 0f) + (bone[w.boneIndex3] ? w.weight3 : 0f);

        /// <returns>Vertices added (0: nothing done).</returns>
        public static int Apply(SkinnedMeshRenderer smr)
        {
            var mesh = smr.sharedMesh;
            if (mesh == null || !mesh.isReadable) return 0;
            int n = mesh.vertexCount;
            var bones = smr.bones;
            var bw = mesh.boneWeights;
            var areaBone = new bool[bones.Length];
            var bustBone = new bool[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                areaBone[b] = bones[b] != null && AreaBone(bones[b].name);
                bustBone[b] = bones[b] != null && bones[b].name.StartsWith("cf_J_Mune", System.StringComparison.Ordinal);
            }
            var vin = new bool[n];
            var vbust = new bool[n];
            for (int v = 0; v < n; v++)
            {
                var w = bw[v];
                vin[v] = On(w, areaBone) >= MinWeight;
                vbust[v] = On(w, bustBone) >= MinWeight;
            }
            int subCount = mesh.subMeshCount;
            var subs = new int[subCount][];
            for (int s = 0; s < subCount; s++) subs[s] = mesh.GetTriangles(s);
            var flat = new List<int>();
            foreach (var tri in subs) flat.AddRange(tri);
            // Split only what is coarser than the breasts of the same mesh: a mesh split before (or a copy of one another
            // plugin made) is not split again.
            var verts = mesh.vertices;
            float Longest(int t)
            {
                var a = verts[flat[t * 3]]; var b = verts[flat[t * 3 + 1]]; var c = verts[flat[t * 3 + 2]];
                return Mathf.Max((a - b).sqrMagnitude, Mathf.Max((b - c).sqrMagnitude, (c - a).sqrMagnitude));
            }
            var bust = new List<float>();
            for (int t = 0; t * 3 < flat.Count; t++)
                if (vbust[flat[t * 3]] && vbust[flat[t * 3 + 1]] && vbust[flat[t * 3 + 2]]) bust.Add(Longest(t));
            if (bust.Count == 0) return 0;
            bust.Sort();
            float above = bust[bust.Count / 2] * Coarser * Coarser; // squared
            var plan = Subdivision.Plan(subs, n, t => vin[flat[t * 3]] && vin[flat[t * 3 + 1]] && vin[flat[t * 3 + 2]] && Longest(t) > above);
            int add = plan.Midpoints.Count;
            if (add == 0) return 0;
            int m = n + add;

            var pos = Grow(verts, add, (a, b) => (a + b) * 0.5f, plan);
            var nrm = mesh.normals;
            var nrmN = nrm.Length == n ? Grow(nrm, add, (a, b) => (a + b).normalized, plan) : null;
            var tan = mesh.tangents;
            var tanN = tan.Length == n ? Grow(tan, add, (a, b) => { var x = ((Vector3)a + (Vector3)b).normalized; return new Vector4(x.x, x.y, x.z, a.w); }, plan) : null;
            var col = mesh.colors;
            var colN = col.Length == n ? Grow(col, add, (a, b) => (a + b) * 0.5f, plan) : null;
            var uvs = new List<Vector4>[8];
            for (int ch = 0; ch < 8; ch++)
            {
                var l = new List<Vector4>();
                mesh.GetUVs(ch, l);
                if (l.Count != n) continue;
                foreach (var mp in plan.Midpoints) l.Add((l[mp.A] + l[mp.B]) * 0.5f);
                uvs[ch] = l;
            }
            var bwN = new BoneWeight[m];
            System.Array.Copy(bw, bwN, n);
            for (int i = 0; i < add; i++) bwN[n + i] = Mix(bw[plan.Midpoints[i].A], bw[plan.Midpoints[i].B]);

            // Blend shapes: read every frame before changing anything.
            int shapes = mesh.blendShapeCount;
            var names = new string[shapes];
            var frames = new List<(float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>[shapes];
            for (int s = 0; s < shapes; s++)
            {
                names[s] = mesh.GetBlendShapeName(s);
                frames[s] = new List<(float, Vector3[], Vector3[], Vector3[])>();
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(s); f++)
                {
                    var dv = new Vector3[n]; var dn = new Vector3[n]; var dt = new Vector3[n];
                    mesh.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    frames[s].Add((mesh.GetBlendShapeFrameWeight(s, f),
                        Grow(dv, add, (a, b) => (a + b) * 0.5f, plan), Grow(dn, add, (a, b) => (a + b) * 0.5f, plan), Grow(dt, add, (a, b) => (a + b) * 0.5f, plan)));
                }
            }
            var weights = new float[shapes];
            for (int s = 0; s < shapes; s++) weights[s] = smr.GetBlendShapeWeight(s);
            var bounds = mesh.bounds;

            if (m > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = pos;
            if (nrmN != null) mesh.normals = nrmN;
            if (tanN != null) mesh.tangents = tanN;
            if (colN != null) mesh.colors = colN;
            for (int ch = 0; ch < 8; ch++) if (uvs[ch] != null) mesh.SetUVs(ch, uvs[ch]);
            mesh.boneWeights = bwN;
            for (int s = 0; s < subCount; s++) mesh.SetTriangles(plan.Triangles[s], s, false);
            if (shapes > 0)
            {
                mesh.ClearBlendShapes();
                for (int s = 0; s < shapes; s++)
                    foreach (var fr in frames[s]) mesh.AddBlendShapeFrame(names[s], fr.w, fr.dv, fr.dn, fr.dt);
            }
            mesh.bounds = bounds;
            smr.sharedMesh = mesh;
            for (int s = 0; s < shapes; s++) smr.SetBlendShapeWeight(s, weights[s]);
            return add;
        }

        private static T[] Grow<T>(T[] a, int add, System.Func<T, T, T> mix, Subdivision.Result plan)
        {
            var o = new T[a.Length + add];
            System.Array.Copy(a, o, a.Length);
            for (int i = 0; i < add; i++) o[a.Length + i] = mix(a[plan.Midpoints[i].A], a[plan.Midpoints[i].B]);
            return o;
        }

        /// <summary>Half of each vertex's weights, the four largest kept, normalised.</summary>
        private static BoneWeight Mix(BoneWeight a, BoneWeight b)
        {
            var d = new Dictionary<int, float>();
            void Put(int i, float w) { if (w <= 0f) return; d.TryGetValue(i, out float x); d[i] = x + w * 0.5f; }
            Put(a.boneIndex0, a.weight0); Put(a.boneIndex1, a.weight1); Put(a.boneIndex2, a.weight2); Put(a.boneIndex3, a.weight3);
            Put(b.boneIndex0, b.weight0); Put(b.boneIndex1, b.weight1); Put(b.boneIndex2, b.weight2); Put(b.boneIndex3, b.weight3);
            var l = new List<KeyValuePair<int, float>>(d);
            l.Sort((x, y) => y.Value.CompareTo(x.Value));
            float sum = 0f;
            for (int i = 0; i < l.Count && i < 4; i++) sum += l[i].Value;
            var o = new BoneWeight();
            if (l.Count > 0) { o.boneIndex0 = l[0].Key; o.weight0 = l[0].Value / sum; }
            if (l.Count > 1) { o.boneIndex1 = l[1].Key; o.weight1 = l[1].Value / sum; }
            if (l.Count > 2) { o.boneIndex2 = l[2].Key; o.weight2 = l[2].Value / sum; }
            if (l.Count > 3) { o.boneIndex3 = l[3].Key; o.weight3 = l[3].Value / sum; }
            return o;
        }
    }
}
