using System.Collections.Generic;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Capsules along the finger segments and over the palm (HS2 has no finger colliders). Internal shapes only:
    /// no Unity colliders, so no physics side effects.</summary>
    internal static class FingerCapsules
    {
        private static readonly string[] Fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };

        private sealed class Hand
        {
            public Transform Wrist = null!;
            public Transform[][] Segments = new Transform[0][]; // per finger: joint 01, 02, 03
            public float[][] Radius = new float[0][]; // per finger and joint: fitted to the mesh, 0 = not fitted
            // Per finger and joint, in the joint's own space: from the bone to the middle of the finger's section (the
            // bone runs near the back of the finger, the pad is thick), and to each of two side-by-side capsules.
            public Vector3[][] Shift = new Vector3[0][], Spread = new Vector3[0][];
        }

        private static readonly Dictionary<int, Hand[]> Cache = new Dictionary<int, Hand[]>();

        /// <summary>Percentile of the skin out from the finger's middle taken as its half width and thickness (dev:
        /// fingerfit); see <see cref="CapsuleFit.Flat"/>.</summary>
        internal static float FitPercentile = 0.85f;

        /// <summary>Part of the second capsule of a flat finger joint: the first one's part plus this.</summary>
        private const int TwinPart = 17;

        /// <summary>Forget the fitted hands: they are fitted again on next use.</summary>
        internal static void Refit() => Cache.Clear();

        private static Hand[] HandsOf(ChaControl chara)
        {
            int id = chara.GetInstanceID();
            if (Cache.TryGetValue(id, out var hands) && hands.Length > 0 && hands[0].Wrist != null) return hands;
            var all = new Dictionary<string, Transform>();
            foreach (var t in chara.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("cf_J_Hand", System.StringComparison.Ordinal) && !all.ContainsKey(t.name)) all[t.name] = t;
            var list = new List<Hand>();
            foreach (var side in new[] { "_L", "_R" })
            {
                if (!all.TryGetValue("cf_J_Hand" + side, out var wrist)) continue;
                var segs = new List<Transform[]>();
                foreach (var f in Fingers)
                {
                    var joints = new List<Transform>();
                    for (int k = 1; k <= 3; k++)
                        if (all.TryGetValue($"cf_J_Hand_{f}0{k}{side}", out var j)) joints.Add(j);
                    if (joints.Count >= 2) segs.Add(joints.ToArray());
                }
                list.Add(new Hand { Wrist = wrist, Segments = segs.ToArray() });
            }
            hands = list.ToArray();
            FitRadii(chara, hands);
            Cache[id] = hands;
            return hands;
        }

        /// <summary>Each finger joint's radius from the body mesh: the skin whose strongest bone is that joint, around its
        /// segment (to the next joint, the last one on past its end), a little inside the skin.</summary>
        private static void FitRadii(ChaControl chara, Hand[] hands)
        {
            var smr = chara.cmpBody != null ? chara.cmpBody.targetCustom.rendBody as SkinnedMeshRenderer : null;
            var byBone = new Dictionary<Transform, List<Vector3>>();
            foreach (var h in hands) foreach (var seg in h.Segments) foreach (var j in seg) byBone[j] = new List<Vector3>();
            if (smr != null && smr.sharedMesh != null)
            {
                var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes; var verts = mesh.vertices; var w = mesh.boneWeights;
                var mat = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++) if (bones[b] != null) mat[b] = bones[b].localToWorldMatrix * bind[b];
                for (int v = 0; v < verts.Length; v++)
                {
                    var bw = w[v];
                    int top = bw.weight0 >= bw.weight1 && bw.weight0 >= bw.weight2 && bw.weight0 >= bw.weight3 ? bw.boneIndex0
                        : bw.weight1 >= bw.weight2 && bw.weight1 >= bw.weight3 ? bw.boneIndex1 : bw.weight2 >= bw.weight3 ? bw.boneIndex2 : bw.boneIndex3;
                    if (top < 0 || top >= bones.Length || bones[top] == null || !byBone.TryGetValue(bones[top], out var list)) continue;
                    var q = Vector3.zero;
                    if (bw.weight0 > 0f) q += mat[bw.boneIndex0].MultiplyPoint3x4(verts[v]) * bw.weight0;
                    if (bw.weight1 > 0f) q += mat[bw.boneIndex1].MultiplyPoint3x4(verts[v]) * bw.weight1;
                    if (bw.weight2 > 0f) q += mat[bw.boneIndex2].MultiplyPoint3x4(verts[v]) * bw.weight2;
                    if (bw.weight3 > 0f) q += mat[bw.boneIndex3].MultiplyPoint3x4(verts[v]) * bw.weight3;
                    list.Add(q);
                }
            }
            var log = new System.Text.StringBuilder();
            foreach (var h in hands)
            {
                h.Radius = new float[h.Segments.Length][];
                h.Shift = new Vector3[h.Segments.Length][];
                h.Spread = new Vector3[h.Segments.Length][];
                for (int f = 0; f < h.Segments.Length; f++)
                {
                    var seg = h.Segments[f];
                    h.Radius[f] = new float[seg.Length];
                    h.Shift[f] = new Vector3[seg.Length];
                    h.Spread[f] = new Vector3[seg.Length];
                    for (int k = 0; k < seg.Length; k++)
                    {
                        var a = seg[k].position;
                        var b = k + 1 < seg.Length ? seg[k + 1].position : a + (a - seg[k - 1].position) * 0.7f;
                        if (CapsuleFit.Flat(a, b, byBone[seg[k]], out var shift, out var spread, out float r, FitPercentile))
                        {
                            h.Radius[f][k] = r;
                            h.Shift[f][k] = seg[k].InverseTransformVector(shift);
                            h.Spread[f][k] = seg[k].InverseTransformVector(spread);
                        }
                        log.Append($"{h.Radius[f][k] * 100f:F1}+{shift.magnitude * 100f:F1}~{spread.magnitude * 100f:F1} ");
                    }
                    log.Append("/ ");
                }
            }
            Plugin.Log.LogInfo($"{chara.fileParam.fullname}: finger radii mm {log}");
        }

        public static int Count(ChaControl chara)
        {
            int n = 0;
            foreach (var h in HandsOf(chara)) n += h.Segments.Length * 3 * 2 + 2;
            return n;
        }

        /// <summary>Adds the capsules of <paramref name="chara"/>'s hands that reach into <paramref name="area"/>.</summary>
        /// <param name="radius">Finger radius where the mesh gives none.</param>
        /// <param name="palm">Add the two round palm capsules (not needed with the fitted, flat hand of <see cref="ArmCapsules"/>).</param>
        public static void Collect(ChaControl chara, float radius, Box3 area, ShapePool pool, List<Shape> into, GripSources? sources = null, bool palm = true)
        {
            foreach (var h in HandsOf(chara))
            {
                if (h.Wrist == null) continue;
                var wp = h.Wrist.position;
                // A hand is at most ~2.5 units (25 cm) long: skip it when its whole reach misses the area.
                if (!area.Overlaps(new Box3(wp, wp).Expanded(2.5f))) continue;
                Transform? index01 = null, little01 = null;
                int first = into.Count, part = 0;
                for (int f = 0; f < h.Segments.Length; f++)
                {
                    var seg = h.Segments[f];
                    float R(int k) => h.Radius.Length > f && h.Radius[f][k] > 0f ? h.Radius[f][k] : radius * (k + 1 < seg.Length ? 1f : 0.9f);
                    for (int k = 0; k < seg.Length; k++)
                    {
                        var a = seg[k].position;
                        var b = k + 1 < seg.Length ? seg[k + 1].position : a + (a - seg[k - 1].position) * 0.7f;
                        bool fitted = h.Radius.Length > f && h.Radius[f][k] > 0f;
                        var shift = fitted ? seg[k].TransformVector(h.Shift[f][k]) : Vector3.zero;
                        var spread = fitted ? seg[k].TransformVector(h.Spread[f][k]) : Vector3.zero;
                        if (spread.sqrMagnitude > 1e-6f) // wider than thick: two capsules side by side
                        {
                            Add(a + shift + spread, b + shift + spread, R(k), area, pool, into, part);
                            Add(a + shift - spread, b + shift - spread, R(k), area, pool, into, part + TwinPart);
                        }
                        else Add(a + shift, b + shift, R(k), area, pool, into, part);
                        part++;
                    }
                    if (seg[0].name.Contains("Index")) index01 = seg[0];
                    if (seg[0].name.Contains("Little")) little01 = seg[0];
                }
                if (palm && index01 != null) Add(wp, index01.position, radius * 1.6f, area, pool, into, part++);
                if (palm && little01 != null) Add(wp, little01.position, radius * 1.6f, area, pool, into, part++);
                // The whole hand grips as one: every capsule of it moves with the wrist.
                if (sources != null) for (int i = first; i < into.Count; i++) sources.Tag(into[i], h.Wrist);
            }
        }

        /// <param name="part">Which capsule of the hand this is, counted also when one is left out (see Shape.Part).</param>
        private static void Add(Vector3 a, Vector3 b, float r, Box3 area, ShapePool pool, List<Shape> into, int part)
        {
            var bounds = new Box3(Vector3.Min(a, b), Vector3.Max(a, b)).Expanded(r);
            if (!bounds.Overlaps(area)) return;
            var c = pool.Capsule(a, b, r);
            c.Part = part;
            c.Fine = true;
            into.Add(c);
        }
    }
}
