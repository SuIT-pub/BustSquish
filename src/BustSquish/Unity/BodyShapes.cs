using System.Collections.Generic;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>A sphere fitted to each breast and each butt cheek of every character, standing for her body when another
    /// character presses against it (the game's hit colliders there stand out of the skin by up to 50 mm). Measured once
    /// per body mesh from the undented skin. A breast's sphere is carried by its root cf_J_Mune00_L/R, so it turns with
    /// the breast giving way; a cheek's by its jiggle bone cf_J_SiriDam01_L/R and shifted by as much as the cheek's
    /// skin moved with its give-way (the bone cf_J_Siri_L/R moves far more than that skin), so the other body meets
    /// the skin where it went, not where it was. Shapes carry <see cref="Shape.Part"/> = <see cref="FirstPart"/> + 0/1 (breast L/R), 2/3 (cheek L/R).</summary>
    internal static class BodyShapes
    {
        public const int FirstPart = 90;
        public static bool IsBodyPart(int part) => part >= FirstPart && part < FirstPart + 4;

        /// <summary>Fits outside this (world units: 30..400 mm) are taken as failed.</summary>
        private const float MinRadius = 0.3f, MaxRadius = 4f;
        /// <summary>A skin point belongs to the part when this much of its weight is on the part's bones: most of it for a
        /// breast; the butt skin hangs only lightly on cf_J_Siri_s (mean 0.15, the rest on the hips and thighs).</summary>
        private static readonly float[] PartWeight = { 0.5f, 0.5f, 0.1f, 0.1f };

        internal sealed class Fit
        {
            public Mesh? Mesh;
            public readonly Transform?[] Carrier = new Transform?[4];
            public readonly Vector3[] Local = new Vector3[4];
            public readonly float[] Radius = new float[4]; // in the carrier's space; 0 = none
            public readonly float[] ErrMm = new float[4];  // mean distance of the part's skin from the sphere
            public Transform[] Shaped = new Transform[0];  // the breast and butt bones the body sliders scale
            public float ScaleKey;
        }

        /// <summary>The body sliders scale the breast and butt bones without changing the mesh: refit when they do.</summary>
        private static float ScaleKey(Transform[] bones)
        {
            float k = 0f; int n = 0;
            foreach (var b in bones) if (b != null) { var s = b.localScale; k += (s.x * 1.7f + s.y * 2.3f + s.z * 2.9f) * (++n); }
            return k;
        }

        private static readonly Dictionary<int, Fit> Fits = new Dictionary<int, Fit>();

        public static void Forget(ChaControl chara) => Fits.Remove(chara.GetInstanceID());

        public static Fit? Get(ChaControl chara)
        {
            var smr = chara.cmpBody != null ? chara.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
            if (smr == null || smr.sharedMesh == null) return null;
            int id = chara.GetInstanceID();
            if (Fits.TryGetValue(id, out var f) && f.Mesh == smr.sharedMesh && Mathf.Abs(ScaleKey(f.Shaped) - f.ScaleKey) < 1e-4f) return f;
            f = Measure(chara, smr);
            Fits[id] = f;
            return f;
        }

        /// <summary>The area a body sphere's part belongs to.</summary>
        public static AreaKind AreaOf(int part) => part - FirstPart < 2 ? AreaKind.Breasts : AreaKind.Butt;

        /// <summary>Whether <paramref name="chara"/>'s fitted shapes stand for the game hit collider
        /// <paramref name="hitName"/> (cf_hit_Mune*/Siri* of a side whose sphere fitted; cf_hit_LegUp*: the leg capsules).</summary>
        public static bool Covers(ChaControl chara, string hitName)
        {
            if (hitName.StartsWith("cf_hit_LegUp", System.StringComparison.Ordinal)) return true;
            var f = Get(chara);
            if (f == null) return false;
            int first = hitName.StartsWith("cf_hit_Mune", System.StringComparison.Ordinal) ? 0 : hitName.StartsWith("cf_hit_Siri", System.StringComparison.Ordinal) ? 2 : -1;
            if (first < 0) return false;
            bool l = f.Radius[first] > 0f, r = f.Radius[first + 1] > 0f;
            if (hitName.EndsWith("_L", System.StringComparison.Ordinal)) return l;
            if (hitName.EndsWith("_R", System.StringComparison.Ordinal)) return r;
            return l && r;
        }

        /// <param name="shift">Per part: how far its skin moved with the give-way (world), added to the sphere.</param>
        /// <param name="fresh">Shapes not tagged as grip sources (a scratch list).</param>
        public static void Collect(ChaControl chara, Box3 area, ShapePool pool, List<Shape> into, GripSources sources, Vector3[] shift, bool fresh = false)
        {
            var f = Get(chara);
            if (f == null) return;
            for (int i = 0; i < 4; i++)
            {
                var t = f.Carrier[i];
                if (t == null || f.Radius[i] <= 0f) continue;
                var c = t.TransformPoint(f.Local[i]) + shift[i];
                float r = f.Radius[i] * Mathf.Abs(t.lossyScale.x);
                var m = new Vector3(r, r, r);
                if (!new Box3(c - m, c + m).Overlaps(area)) continue;
                Shape s = pool.Sphere(c, r);
                s.Part = FirstPart + i;
                if (!fresh) sources.Tag(s, t);
                into.Add(s);
            }
        }

        private static Fit Measure(ChaControl chara, SkinnedMeshRenderer smr)
        {
            var f = new Fit { Mesh = smr.sharedMesh };
            var byName = new Dictionary<string, Transform>();
            foreach (var t in chara.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            Transform? Bone(params string[] names) { foreach (var n in names) if (byName.TryGetValue(n, out var t)) return t; return null; }
            f.Carrier[0] = Bone("cf_J_Mune00_L", "cf_J_Mune00");
            f.Carrier[1] = Bone("cf_J_Mune00_R", "cf_J_Mune00");
            f.Carrier[2] = Bone("cf_J_SiriDam01_L", "cf_J_SiriDam_L", "cf_J_Kosi02");
            f.Carrier[3] = Bone("cf_J_SiriDam01_R", "cf_J_SiriDam_R", "cf_J_Kosi02");

            var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes;
            // The undented skin: our rest copy where we deform this mesh in place.
            Vector3[] verts = mesh.vertices;
            foreach (var c in SquishController.All)
                if (c != null && c.ChaControl == chara && c.Body != null && c.Body.Renderer == smr && c.Body.RestVertices.Length == verts.Length)
                { verts = c.Body.RestVertices; break; }
            var weights = mesh.boneWeights;
            var skinMat = new Matrix4x4[bones.Length];
            var part = new int[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                part[b] = -1;
                if (bones[b] == null) continue;
                skinMat[b] = bones[b].localToWorldMatrix * bind[b];
                string n = bones[b].name;
                int side = n.EndsWith("_L", System.StringComparison.Ordinal) ? 0 : n.EndsWith("_R", System.StringComparison.Ordinal) ? 1 : -1;
                if (side < 0) continue;
                if (n.StartsWith("cf_J_Mune", System.StringComparison.Ordinal)) part[b] = side;
                else if (n.StartsWith("cf_J_Siri_s_", System.StringComparison.Ordinal)) part[b] = 2 + side;
            }
            var shaped = new List<Transform>();
            for (int b = 0; b < bones.Length; b++) if (part[b] >= 0) shaped.Add(bones[b]);
            f.Shaped = shaped.ToArray(); f.ScaleKey = ScaleKey(f.Shaped);
            var pts = new List<Vector3>[4];
            for (int i = 0; i < 4; i++) pts[i] = new List<Vector3>();
            var wsum = new float[4];
            for (int v = 0; v < verts.Length && v < weights.Length; v++)
            {
                var w = weights[v];
                for (int i = 0; i < 4; i++) wsum[i] = 0f;
                void Add(int bi, float wt) { if (wt > 0f && bi >= 0 && bi < part.Length && part[bi] >= 0) wsum[part[bi]] += wt; }
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                for (int i = 0; i < 4; i++) if (wsum[i] > PartWeight[i]) { pts[i].Add(Skin(verts[v], w, skinMat)); break; }
            }
            for (int i = 0; i < 4; i++)
            {
                var t = f.Carrier[i];
                Vector3 c = Vector3.zero; float r = 0f;
                bool ok = t != null && SphereFit.Fit(pts[i], out c, out r);
                if (!ok || r < MinRadius || r > MaxRadius)
                {
                    Plugin.Log.LogInfo($"{chara.fileParam.fullname}: body sphere {i} not fitted ({pts[i].Count} points, carrier {(t != null ? t.name : "none")}, radius {(ok ? (r * 100f).ToString("F0") : "-")} mm)");
                    continue;
                }
                float err = 0f; foreach (var p in pts[i]) err += Mathf.Abs((p - c).magnitude - r);
                f.ErrMm[i] = err / pts[i].Count * 100f;
                f.Local[i] = t!.InverseTransformPoint(c);
                f.Radius[i] = r / Mathf.Max(1e-6f, Mathf.Abs(t.lossyScale.x));
            }
            Plugin.Log.LogInfo($"{chara.fileParam.fullname}: body spheres mm breast {Mm(f, 0)}/{Mm(f, 1)} cheek {Mm(f, 2)}/{Mm(f, 3)}");
            return f;
        }

        public static string Mm(Fit f, int i) => $"{f.Radius[i] * 100f:F0}(±{f.ErrMm[i]:F0})";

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
