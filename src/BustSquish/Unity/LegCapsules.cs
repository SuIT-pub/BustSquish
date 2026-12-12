using System.Collections.Generic;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Capsules along every character's legs (upper and lower thigh, lower leg), radii fitted to that
    /// character's body mesh like <see cref="ArmCapsules"/>. They press the butt and thigh areas (another character's
    /// legs, a character's other leg), never the breasts. Shapes carry <see cref="Shape.Part"/> =
    /// <see cref="FirstPart"/> + side * 3 + segment and move with the leg's thigh bone (cf_J_LegUp00_L/R).</summary>
    internal static class LegCapsules
    {
        public const int FirstPart = 80;
        public static bool IsLegPart(int part) => part >= FirstPart && part < FirstPart + 6;
        public static int SideOfPart(int part) => (part - FirstPart) / 3;
        /// <summary>The thigh's two capsules (not the calf).</summary>
        public static bool IsThighPart(int part) => IsLegPart(part) && (part - FirstPart) % 3 < 2;

        /// <summary>Segments: joint from, joint to, the part of that line (0..1), the skin bones (name prefixes).</summary>
        private static readonly (string from, string to, float t0, float t1, string[] skin)[] Segments =
        {
            ("cf_J_LegUp00_", "cf_J_LegLow01_", 0.1f, 0.55f, new[] { "cf_J_LegUp" }),
            ("cf_J_LegUp00_", "cf_J_LegLow01_", 0.55f, 1f, new[] { "cf_J_LegUp", "cf_J_LegKnee" }),
            ("cf_J_LegLow01_", "cf_J_Foot01_", 0f, 0.9f, new[] { "cf_J_LegLow" }),
        };

        internal sealed class Fit
        {
            public Mesh? Mesh;
            public readonly Transform?[] From = new Transform?[6], To = new Transform?[6];
            public readonly float[] Radius = new float[6];
            public readonly Transform?[] Thigh = new Transform?[2];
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

        public static void Collect(ChaControl chara, Box3 area, ShapePool pool, List<Shape> into, GripSources sources)
        {
            var f = Get(chara);
            if (f == null) return;
            for (int i = 0; i < 6; i++)
            {
                var a = f.From[i]; var b = f.To[i]; float r = f.Radius[i];
                var thigh = f.Thigh[i / 3];
                if (a == null || b == null || thigh == null || r <= 0f) continue;
                var seg = Segments[i % 3];
                var pa = a.position; var pb = b.position;
                var sa = Vector3.LerpUnclamped(pa, pb, seg.t0); var sb = Vector3.LerpUnclamped(pa, pb, seg.t1);
                var bounds = new Box3(Vector3.Min(sa, sb), Vector3.Max(sa, sb)).Expanded(r);
                if (!bounds.Overlaps(area)) continue;
                var s = pool.Capsule(sa, sb, r);
                s.Part = FirstPart + i;
                into.Add(sources.Tag(s, thigh));
            }
        }

        private static Fit Measure(ChaControl chara, SkinnedMeshRenderer smr)
        {
            var f = new Fit { Mesh = smr.sharedMesh };
            var byName = new Dictionary<string, Transform>();
            foreach (var t in chara.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes;
            var verts = mesh.vertices; var weights = mesh.boneWeights;
            var skinMat = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++) if (bones[b] != null) skinMat[b] = bones[b].localToWorldMatrix * bind[b];
            var pts = new List<Vector3>[6];
            for (int i = 0; i < 6; i++) pts[i] = new List<Vector3>();
            for (int side = 0; side < 2; side++)
            {
                string sfx = side == 0 ? "L" : "R";
                byName.TryGetValue("cf_J_LegUp00_" + sfx, out var thigh);
                f.Thigh[side] = thigh;
                for (int s = 0; s < 3; s++)
                {
                    int i = side * 3 + s;
                    byName.TryGetValue(Segments[s].from + sfx, out var a);
                    byName.TryGetValue(Segments[s].to + sfx, out var b);
                    f.From[i] = a; f.To[i] = b;
                }
            }
            for (int v = 0; v < verts.Length; v++)
            {
                var w = weights[v];
                int top = w.weight0 >= w.weight1 && w.weight0 >= w.weight2 && w.weight0 >= w.weight3 ? w.boneIndex0
                    : w.weight1 >= w.weight2 && w.weight1 >= w.weight3 ? w.boneIndex1
                    : w.weight2 >= w.weight3 ? w.boneIndex2 : w.boneIndex3;
                if (top < 0 || top >= bones.Length || bones[top] == null) continue;
                string n = bones[top].name;
                int side = n.EndsWith("_L") ? 0 : n.EndsWith("_R") ? 1 : -1;
                if (side < 0) continue;
                Vector3? p = null;
                for (int s = 0; s < 3; s++)
                {
                    var seg = Segments[s];
                    bool skin = false;
                    foreach (var pre in seg.skin) if (n.StartsWith(pre, System.StringComparison.Ordinal)) { skin = true; break; }
                    if (!skin) continue;
                    int i = side * 3 + s;
                    var a = f.From[i]; var b = f.To[i];
                    if (a == null || b == null) continue;
                    p ??= Skin(verts[v], w, skinMat);
                    var ab = b.position - a.position; float len2 = ab.sqrMagnitude;
                    float t = len2 > 0f ? Vector3.Dot(p.Value - a.position, ab) / len2 : -1f;
                    if (t >= seg.t0 && t <= seg.t1) pts[i].Add(p.Value);
                }
            }
            for (int i = 0; i < 6; i++)
            {
                var a = f.From[i]; var b = f.To[i];
                if (a == null || b == null) continue;
                var seg = Segments[i % 3];
                var sa = Vector3.LerpUnclamped(a.position, b.position, seg.t0); var sb = Vector3.LerpUnclamped(a.position, b.position, seg.t1);
                f.Radius[i] = pts[i].Count >= CapsuleFit.MinPoints ? CapsuleFit.Radius(sa, sb, pts[i]) : 0f;
            }
            Plugin.Log.LogInfo($"{chara.fileParam.fullname}: leg capsules mm L {Mm(f, 0)} R {Mm(f, 1)}");
            return f;
        }

        public static string Mm(Fit f, int side) =>
            $"{f.Radius[side * 3] * 100f:F0}/{f.Radius[side * 3 + 1] * 100f:F0}/{f.Radius[side * 3 + 2] * 100f:F0}";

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
