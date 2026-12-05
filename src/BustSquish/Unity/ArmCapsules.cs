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

        internal sealed class Fit
        {
            public Mesh? Mesh;
            /// <summary>[side * 3 + segment]: start and end joint, fitted world radius (0 = not fitted).</summary>
            public readonly Transform?[] From = new Transform?[6], To = new Transform?[6];
            public readonly float[] Radius = new float[6];
        }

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
                var bounds = new Box3(Vector3.Min(pa, pb), Vector3.Max(pa, pb)).Expanded(r);
                if (!bounds.Overlaps(area)) continue;
                var s = pool.Capsule(pa, pb, r);
                s.Part = 48 + i; // the hand capsule starts at the wrist, the source of the finger capsules (parts 0..~25)
                into.Add(sources != null ? sources.Tag(s, a) : s);
            }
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
            for (int i = 0; i < 6; i++) pts[i] = new List<Vector3>();
            for (int v = 0; v < verts.Length; v++)
            {
                var w = weights[v];
                int top = w.weight0 >= w.weight1 && w.weight0 >= w.weight2 && w.weight0 >= w.weight3 ? w.boneIndex0
                    : w.weight1 >= w.weight2 && w.weight1 >= w.weight3 ? w.boneIndex1
                    : w.weight2 >= w.weight3 ? w.boneIndex2 : w.boneIndex3;
                if (top < 0 || top >= boneSeg.Length || boneSeg[top] < 0) continue;
                pts[boneSeg[top]].Add(Skin(verts[v], w, skinMat));
            }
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
                }
            }
            Plugin.Log.LogInfo($"{chara.fileParam.fullname}: arm capsules mm L {Mm(f, 0)} R {Mm(f, 1)}");
            return f;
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
