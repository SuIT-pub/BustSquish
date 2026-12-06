using System.Collections.Generic;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Capsules along every character's upper arm, forearm and hand, with radii fitted to that character's
    /// body mesh (the colliders the game and collider mods put on the arms are much thicker than the visible arm).</summary>
    internal static class ArmCapsules
    {
        /// <summary>Segment start/end joints; the skin of the segment is the vertices whose strongest bone starts with
        /// the given prefix.</summary>
        private static readonly (string from, string to, string skin)[] Segments =
        {
            ("cf_J_ArmUp00_", "cf_J_ArmLow01_", "cf_J_ArmUp"),
            ("cf_J_ArmLow01_", "cf_J_Hand_", "cf_J_ArmLow"),
            ("cf_J_Hand_", "cf_J_Hand_Middle01_", "cf_J_Hand_"),
        };
        public const int SegmentCount = 3;

        /// <summary>Most skin points per segment refitted every frame (forearm and hand are flat and turn with the wrist).</summary>
        public const int Samples = 96;

        internal sealed class Fit
        {
            public Mesh? Mesh;
            /// <summary>[side * 3 + segment]: start and end joint, fitted world radius (0 = not fitted).</summary>
            public readonly Transform?[] From = new Transform?[6], To = new Transform?[6];
            public readonly float[] Radius = new float[6];
            /// <summary>Per segment: skin points to refit from (vertex, its bones and weights), for the flat ones.</summary>
            public readonly Vector3[][] SampleVert = new Vector3[6][];
            public readonly int[][] SampleBone = new int[6][];
            public readonly float[][] SampleWeight = new float[6][];
            public Transform?[] Bones = new Transform?[0];
            public Matrix4x4[] Bind = new Matrix4x4[0];
            public readonly List<Vector3> Points = new List<Vector3>();
            /// <summary>Per side: the knuckles (index, middle, ring, little 01) the palm fans out to.</summary>
            public readonly Transform?[][] Knuckles = { new Transform?[4], new Transform?[4] };
        }

        private static readonly string[] KnuckleNames = { "cf_J_Hand_Index01_", "cf_J_Hand_Middle01_", "cf_J_Hand_Ring01_", "cf_J_Hand_Little01_" };

        /// <summary>Parts of the palm's fan capsules, per side (the hand's own two, then two left free above the arms).</summary>
        private static readonly int[][] PalmParts = { new[] { 52, 53, 60, 61 }, new[] { 58, 59, 62, 63 } };

        /// <summary>Forearm and hand are flat: fitted with two capsules side by side.</summary>
        private static bool IsFlat(int i) => i % 3 != 0;

        private static readonly Dictionary<int, Fit> Fits = new Dictionary<int, Fit>();

        public static void Forget(ChaControl chara) => Fits.Remove(chara.GetInstanceID());

        public static Fit? Get(ChaControl chara)
        {
            var smr = chara.cmpBody != null ? chara.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
            if (smr == null || smr.sharedMesh == null) return null;
            int id = chara.GetInstanceID();
            if (Fits.TryGetValue(id, out var f) && f.Mesh == smr.sharedMesh) return f;
            f = Measure(chara, smr);
            Fits[id] = f;
            return f;
        }

        public static void Collect(ChaControl chara, Box3 area, ShapePool pool, List<Shape> into, GripSources? sources)
        {
            var f = Get(chara);
            if (f == null) return;
            for (int i = 0; i < 6; i++)
            {
                var a = f.From[i]; var b = f.To[i]; float r = f.Radius[i];
                if (a == null || b == null || r <= 0f) continue;
                var pa = a.position; var pb = b.position;
                if (i % 3 == 0) pa = CapsuleFit.UpperArmStart(pa, pb); // keep out of the armpit
                var bounds = new Box3(Vector3.Min(pa, pb), Vector3.Max(pa, pb)).Expanded(r * 1.6f);
                if (!bounds.Overlaps(area)) continue;
                if (IsFlat(i) && Sampled(f, i) && CapsuleFit.Flat(pa, pb, f.Points, out var shift, out var spread, out float fr))
                {
                    if (i % 3 == 2 && Fan(f, i / 3, pa + shift, shift, fr, a, pool, into, sources)) continue;
                    Add(pa + shift + spread, pb + shift + spread, fr, 48 + i * 2, a, pool, into, sources);
                    Add(pa + shift - spread, pb + shift - spread, fr, 49 + i * 2, a, pool, into, sources);
                }
                else Add(pa, pb, r, 48 + i * 2, a, pool, into, sources); // the hand starts at the wrist, the source of the finger capsules (parts 0..~16)
            }
        }

        /// <summary>The palm widens from the wrist to the knuckles: capsules fanning out from the wrist to each knuckle,
        /// as thick as the palm, moved off the bones to the palm's middle like the fitted pair. False without knuckles.</summary>
        private static bool Fan(Fit f, int side, Vector3 wrist, Vector3 shift, float r, Transform source, ShapePool pool, List<Shape> into, GripSources? sources)
        {
            var k = f.Knuckles[side];
            for (int j = 0; j < k.Length; j++) if (k[j] == null) return false;
            for (int j = 0; j < k.Length; j++) Add(wrist, k[j]!.position + shift, r, PalmParts[side][j], source, pool, into, sources);
            return true;
        }

        private static void Add(Vector3 pa, Vector3 pb, float r, int part, Transform source, ShapePool pool, List<Shape> into, GripSources? sources)
        {
            var s = pool.Capsule(pa, pb, r);
            s.Part = part;
            into.Add(sources != null ? sources.Tag(s, source) : s);
        }

        /// <summary>Skins segment <paramref name="i"/>'s sample points where they are now into <see cref="Fit.Points"/>.</summary>
        private static bool Sampled(Fit f, int i)
        {
            var v = f.SampleVert[i];
            f.Points.Clear();
            if (v == null || v.Length < CapsuleFit.MinPoints) return false;
            var bi = f.SampleBone[i]; var bw = f.SampleWeight[i];
            for (int k = 0; k < v.Length; k++)
            {
                var q = Vector3.zero;
                for (int j = 0; j < 4; j++)
                {
                    float w = bw[k * 4 + j];
                    if (w <= 0f) continue;
                    var t = f.Bones[bi[k * 4 + j]];
                    if (t == null) return false;
                    q += (t.localToWorldMatrix * f.Bind[bi[k * 4 + j]]).MultiplyPoint3x4(v[k]) * w;
                }
                f.Points.Add(q);
            }
            return true;
        }

        private static Fit Measure(ChaControl chara, SkinnedMeshRenderer smr)
        {
            var f = new Fit { Mesh = smr.sharedMesh };
            var all = chara.GetComponentsInChildren<Transform>(true);
            var byName = new Dictionary<string, Transform>();
            foreach (var t in all) if (!byName.ContainsKey(t.name)) byName[t.name] = t;

            var mesh = smr.sharedMesh;
            var bones = smr.bones;
            var bind = mesh.bindposes;
            var verts = mesh.vertices;
            var weights = mesh.boneWeights;
            // Which segment (side*3+seg) each skin bone belongs to, −1 for none.
            var boneSeg = new int[bones.Length];
            var skinMat = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                boneSeg[b] = -1;
                var t = bones[b];
                if (t == null) continue;
                skinMat[b] = t.localToWorldMatrix * bind[b];
                string n = t.name;
                int side = n.EndsWith("_L") ? 0 : n.EndsWith("_R") ? 1 : -1;
                if (side < 0) continue;
                for (int s = 0; s < SegmentCount; s++)
                {
                    if (!n.StartsWith(Segments[s].skin)) continue;
                    if (s == 2 && IsFinger(n)) continue;
                    boneSeg[b] = side * 3 + s;
                    break;
                }
            }
            var pts = new List<Vector3>[6];
            var idx = new List<int>[6];
            for (int i = 0; i < 6; i++) { pts[i] = new List<Vector3>(); idx[i] = new List<int>(); }
            for (int v = 0; v < verts.Length; v++)
            {
                var w = weights[v];
                int top = w.weight0 >= w.weight1 && w.weight0 >= w.weight2 && w.weight0 >= w.weight3 ? w.boneIndex0
                    : w.weight1 >= w.weight2 && w.weight1 >= w.weight3 ? w.boneIndex1
                    : w.weight2 >= w.weight3 ? w.boneIndex2 : w.boneIndex3;
                if (top < 0 || top >= boneSeg.Length || boneSeg[top] < 0) continue;
                pts[boneSeg[top]].Add(Skin(verts[v], w, skinMat));
                idx[boneSeg[top]].Add(v);
            }
            f.Bones = bones; f.Bind = bind;
            for (int side = 0; side < 2; side++)
            {
                string sfx = side == 0 ? "L" : "R";
                for (int s = 0; s < SegmentCount; s++)
                {
                    int i = side * 3 + s;
                    byName.TryGetValue(Segments[s].from + sfx, out var a);
                    byName.TryGetValue(Segments[s].to + sfx, out var b);
                    f.From[i] = a; f.To[i] = b;
                    if (a != null && b != null) f.Radius[i] = CapsuleFit.Radius(a.position, b.position, pts[i]);
                    if (a != null && b != null && IsFlat(i)) Sample(f, i, a.position, b.position, pts[i], idx[i], verts, weights);
                }
            }
            for (int side = 0; side < 2; side++)
                for (int j = 0; j < KnuckleNames.Length; j++)
                {
                    byName.TryGetValue(KnuckleNames[j] + (side == 0 ? "L" : "R"), out var kn);
                    f.Knuckles[side][j] = kn;
                }
            Plugin.Log.LogInfo($"{chara.fileParam.fullname}: arm capsules mm L {Mm(f, 0)} R {Mm(f, 1)}");
            return f;
        }

        /// <summary>Keeps up to <see cref="Samples"/> of the segment's skin points that project into its middle.</summary>
        private static void Sample(Fit f, int i, Vector3 a, Vector3 b, List<Vector3> pts, List<int> idx, Vector3[] verts, BoneWeight[] weights)
        {
            var ab = b - a; float len2 = ab.sqrMagnitude;
            var keep = new List<int>();
            for (int k = 0; k < pts.Count; k++)
            {
                float t = len2 > 0f ? Vector3.Dot(pts[k] - a, ab) / len2 : -1f;
                if (t >= 0.1f && t <= 0.9f) keep.Add(idx[k]);
            }
            int n = Mathf.Min(Samples, keep.Count);
            var sv = new Vector3[n]; var sb = new int[n * 4]; var sw = new float[n * 4];
            for (int k = 0; k < n; k++)
            {
                int v = keep[(int)((long)k * keep.Count / n)];
                var w = weights[v];
                sv[k] = verts[v];
                sb[k * 4] = w.boneIndex0; sb[k * 4 + 1] = w.boneIndex1; sb[k * 4 + 2] = w.boneIndex2; sb[k * 4 + 3] = w.boneIndex3;
                sw[k * 4] = w.weight0; sw[k * 4 + 1] = w.weight1; sw[k * 4 + 2] = w.weight2; sw[k * 4 + 3] = w.weight3;
            }
            f.SampleVert[i] = sv; f.SampleBone[i] = sb; f.SampleWeight[i] = sw;
        }

        public static string Mm(Fit f, int side) =>
            $"{f.Radius[side * 3] * 100f:F0}/{f.Radius[side * 3 + 1] * 100f:F0}/{f.Radius[side * 3 + 2] * 100f:F0}";

        private static bool IsFinger(string n) =>
            n.Contains("Thumb") || n.Contains("Index") || n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little");

        private static Vector3 Skin(Vector3 v, BoneWeight w, Matrix4x4[] m)
        {
            var p = Vector3.zero;
            if (w.weight0 > 0f) p += m[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0;
            if (w.weight1 > 0f) p += m[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1;
            if (w.weight2 > 0f) p += m[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2;
            if (w.weight3 > 0f) p += m[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
            return p;
        }
    }
}
