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
            /// <summary>[side * 3 + segment]: the skin's median distance from the segment (for the sleeves' thickness).</summary>
            public readonly float[] SkinMedian = new float[6];
            /// <summary>[side * 3 + segment]: how much a sleeve or glove grows the capsule (world units).</summary>
            public readonly float[] Cloth = new float[6];
            /// <summary>What the character wore when <see cref="Cloth"/> was measured, and the frames to measure again at.</summary>
            public int ClothSig = int.MinValue;
            public int ClothAt = -1, ClothAgainAt = -1;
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
            bool sleeves = Plugin.Cfg.Sleeves;
            if (sleeves) UpdateCloth(chara, f);
            for (int i = 0; i < 6; i++)
            {
                var a = f.From[i]; var b = f.To[i]; float r = f.Radius[i];
                if (a == null || b == null || r <= 0f) continue;
                float cloth = sleeves ? f.Cloth[i] : 0f;
                r += cloth;
                var pa = a.position; var pb = b.position;
                if (i % 3 == 0) pa = CapsuleFit.UpperArmStart(pa, pb); // keep out of the armpit
                var bounds = new Box3(Vector3.Min(pa, pb), Vector3.Max(pa, pb)).Expanded(r * 1.6f);
                if (!bounds.Overlaps(area)) continue;
                if (IsFlat(i) && Sampled(f, i) && CapsuleFit.Flat(pa, pb, f.Points, out var shift, out var spread, out float fr))
                {
                    fr += cloth;
                    if (i % 3 == 2 && Fan(f, i / 3, pa + shift, shift, fr, a, pool, into, sources)) continue;
                    Add(pa + shift + spread, pb + shift + spread, fr, 48 + i * 2, a, pool, into, sources, i % 3 == 2);
                    Add(pa + shift - spread, pb + shift - spread, fr, 49 + i * 2, a, pool, into, sources, i % 3 == 2);
                }
                else Add(pa, pb, r, 48 + i * 2, a, pool, into, sources, i % 3 == 2); // the hand starts at the wrist, the source of the finger capsules (parts 0..~16)
            }
        }

        /// <summary>Frames after a change of clothes before the sleeves are measured, and again later (other plugins fit a
        /// garment to the body a while after it is put on).</summary>
        private const int ClothSettle = 30, ClothAgain = 180;

        /// <summary>Measures how far sleeves and gloves lie out from the arms once the clothes have changed and settled.</summary>
        private static void UpdateCloth(ChaControl chara, Fit f)
        {
            int sig = ClothSignature(chara);
            int now = Time.frameCount;
            if (sig != f.ClothSig)
            {
                // Bare arms until the new clothes are measured.
                f.ClothSig = sig;
                System.Array.Clear(f.Cloth, 0, f.Cloth.Length);
                f.ClothAt = now + ClothSettle;
                f.ClothAgainAt = now + ClothAgain;
                return;
            }
            if (f.ClothAt >= 0 && now >= f.ClothAt) { f.ClothAt = -1; MeasureCloth(chara, f); }
            else if (f.ClothAgainAt >= 0 && now >= f.ClothAgainAt) { f.ClothAgainAt = -1; MeasureCloth(chara, f); }
        }

        /// <summary>The worn clothes (game slots), shown or not, as a hash: cheap enough for every frame, no garbage.</summary>
        private static int ClothSignature(ChaControl chara)
        {
            int h = 17;
            var objs = chara.objClothes;
            if (objs != null)
                foreach (var o in objs) h = unchecked(h * 31 + (o != null && o.activeInHierarchy ? o.GetInstanceID() : 0));
            return h;
        }

        private static readonly List<Vector3>[] _clothPts = { new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };

        /// <summary>Per arm segment, the worn clothes' vertices on it (strongest bone of the segment, as for the skin) where
        /// they are drawn now, and from them the fabric's distance out from the skin.</summary>
        private static void MeasureCloth(ChaControl chara, Fit f)
        {
            foreach (var l in _clothPts) l.Clear();
            LastClothInfo = "";
            var objs = chara.objClothes;
            if (objs != null)
                foreach (var o in objs)
                {
                    if (o == null || !o.activeInHierarchy) continue;
                    foreach (var r in o.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    {
                        if (!r.enabled || r.sharedMesh == null) continue;
                        if (!r.sharedMesh.isReadable) { LastClothInfo += $"{r.name} not readable; "; continue; }
                        var bones = r.bones;
                        var seg = new int[bones.Length];
                        bool any = false;
                        for (int b = 0; b < bones.Length; b++) { seg[b] = SegmentOf(bones[b]); any |= seg[b] >= 0; }
                        if (!any)
                        {
                            var names = new List<string>();
                            foreach (var bb in bones) if (bb != null && (bb.name.Contains("Arm") || bb.name.Contains("Hand")) && names.Count < 8) names.Add(bb.name);
                            LastClothInfo += $"{r.name}: no arm bones ({bones.Length} bones; {string.Join(",", names.ToArray())}); ";
                            continue;
                        }
                        var weights = r.sharedMesh.boneWeights;
                        var baked = new Mesh();
                        r.BakeMesh(baked);
                        var v = baked.vertices;
                        Object.Destroy(baked);
                        if (v.Length != weights.Length) continue;
                        var m = r.transform.localToWorldMatrix;
                        for (int k = 0; k < v.Length; k++)
                        {
                            var w = weights[k];
                            int top = w.weight0 >= w.weight1 && w.weight0 >= w.weight2 && w.weight0 >= w.weight3 ? w.boneIndex0
                                : w.weight1 >= w.weight2 && w.weight1 >= w.weight3 ? w.boneIndex1
                                : w.weight2 >= w.weight3 ? w.boneIndex2 : w.boneIndex3;
                            if (top < 0 || top >= seg.Length || seg[top] < 0) continue;
                            _clothPts[seg[top]].Add(m.MultiplyPoint3x4(v[k]));
                        }
                    }
                }
            bool anyCloth = false;
            for (int i = 0; i < 6; i++)
            {
                f.Cloth[i] = 0f;
                var a = f.From[i]; var b = f.To[i];
                if (a == null || b == null) continue;
                if (!CapsuleFit.Covers(a.position, b.position, _clothPts[i])) { LastClothInfo += $"seg {i}: {_clothPts[i].Count} pts, not covered; "; continue; }
                f.Cloth[i] = CapsuleFit.ClothThickness(a.position, b.position, f.SkinMedian[i], _clothPts[i]);
                LastClothInfo += $"seg {i}: {_clothPts[i].Count} pts, skin {f.SkinMedian[i] * 100f:F1} cloth {CapsuleFit.Radius(a.position, b.position, _clothPts[i], 0.5f) * 100f:F1} mm -> {f.Cloth[i] * 100f:F1}; ";
                anyCloth |= f.Cloth[i] > 0f;
            }
            if (anyCloth) Plugin.Log.LogInfo($"{chara.fileParam.fullname}: sleeves and gloves add mm L {ClothMm(f, 0)} R {ClothMm(f, 1)}");
        }

        /// <summary>Dev: what the last measurement saw.</summary>
        public static string LastClothInfo = "";

        /// <summary>Dev: measure now.</summary>
        public static string MeasureNow(ChaControl chara)
        {
            var f = Get(chara);
            if (f == null) return "no fit";
            MeasureCloth(chara, f);
            return $"L {ClothMm(f, 0)} R {ClothMm(f, 1)} mm; " + LastClothInfo;
        }

        private static string ClothMm(Fit f, int side) =>
            $"{f.Cloth[side * 3] * 100f:F0}/{f.Cloth[side * 3 + 1] * 100f:F0}/{f.Cloth[side * 3 + 2] * 100f:F0}";

        /// <summary>Arm segment (side * 3 + segment) a bone belongs to by its name, −1 for none (fingers are not the hand).</summary>
        private static int SegmentOf(Transform? t)
        {
            if (t == null) return -1;
            string n = t.name;
            // Clothes often carry their own copies of the bones, named with a suffix: cf_J_ArmUp00_L_cloth_gloves.
            int cut = n.IndexOf("_L_", System.StringComparison.Ordinal);
            if (cut < 0) cut = n.IndexOf("_R_", System.StringComparison.Ordinal);
            if (cut >= 0) n = n.Substring(0, cut + 2);
            int side = n.EndsWith("_L") ? 0 : n.EndsWith("_R") ? 1 : -1;
            if (side < 0) return -1;
            for (int s = 0; s < SegmentCount; s++)
            {
                if (!n.StartsWith(Segments[s].skin)) continue;
                if (s == 2 && IsFinger(n)) return -1;
                return side * 3 + s;
            }
            return -1;
        }

        /// <summary>The palm widens from the wrist to the knuckles: capsules fanning out from the wrist to each knuckle,
        /// as thick as the palm, moved off the bones to the palm's middle like the fitted pair. False without knuckles.</summary>
        private static bool Fan(Fit f, int side, Vector3 wrist, Vector3 shift, float r, Transform source, ShapePool pool, List<Shape> into, GripSources? sources)
        {
            var k = f.Knuckles[side];
            for (int j = 0; j < k.Length; j++) if (k[j] == null) return false;
            for (int j = 0; j < k.Length; j++) Add(wrist, k[j]!.position + shift, r, PalmParts[side][j], source, pool, into, sources, true);
            return true;
        }

        /// <param name="fine">The hand (not upper arm or forearm): the skin under it is solved finer.</param>
        private static void Add(Vector3 pa, Vector3 pb, float r, int part, Transform source, ShapePool pool, List<Shape> into, GripSources? sources, bool fine)
        {
            var s = pool.Capsule(pa, pb, r);
            s.Part = part;
            s.Fine = fine;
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
                    if (a != null && b != null) f.SkinMedian[i] = CapsuleFit.Radius(a.position, b.position, pts[i], 0.5f);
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
