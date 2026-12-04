using System.Collections.Generic;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Grip per breast: each touching source holds the breast by static friction (see <see cref="GripAnchors"/>).
    /// The result is a force per side, added to that side's share in <see cref="BreastForce"/>.</summary>
    internal sealed class BreastGrip
    {
        /// <summary>Force per world unit of drag (tuned in game; ~ the breast's own spring, so the loop stays calm).</summary>
        public const float Stiffness = 0.05f;
        /// <summary>Friction coefficient at Grip 1. Our push force is far below what a real press would carry, so the
        /// setting's 0..1 maps onto 0..4 (tuned: Grip 0.5 lets a front press drag the breast ~1.5 cm).</summary>
        public const float FrictionAtFullGrip = 4f;
        /// <summary>Most force one source can drag with: measured, this share lifts the breast ~15 mm.</summary>
        public const float MaxForce = 0.0075f;

        private struct Acc { public Vector3 Pos, Push; public float W; }

        private readonly GripAnchors[] _anchors = { new GripAnchors(), new GripAnchors() };
        private readonly Transform?[] _bone = new Transform?[2];
        private readonly Dictionary<int, Acc>[] _acc = { new Dictionary<int, Acc>(), new Dictionary<int, Acc>() };
        private readonly List<int> _drop = new List<int>();
        public readonly List<string> Report = new List<string>();

        public bool Active => _anchors[0].Count > 0 || _anchors[1].Count > 0;

        public void Find(ChaControl cha)
        {
            foreach (var t in cha.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "cf_J_Mune02_s_L") _bone[0] = t;
                else if (t.name == "cf_J_Mune02_s_R") _bone[1] = t;
            }
        }

        public void Clear()
        {
            _anchors[0].Clear();
            _anchors[1].Clear();
            Report.Clear();
        }

        /// <param name="forcePerPush">Give way × force gain: turns a summed push into force.</param>
        public void Update(Vector3[] rawPush, int[] rawShape, IReadOnlyList<Shape> shapes, Vector3[] regionPos, RegionTopology topo,
            float[] follow, byte[] groupSide, GripSources sources, float forcePerPush, float grip, out Vector3 extraL, out Vector3 extraR)
        {
            extraL = extraR = Vector3.zero;
            Report.Clear();
            if (grip <= 0f || forcePerPush <= 0f) { Clear(); return; }
            grip *= FrictionAtFullGrip;
            _acc[0].Clear(); _acc[1].Clear();
            for (int g = 0; g < rawShape.Length; g++)
            {
                int si = rawShape[g];
                if (si < 0) continue;
                int id = shapes[si].SourceId;
                if (id == 0) continue;
                float w = topo.Area[g] * follow[g];
                if (w <= 0f) continue;
                var acc = _acc[groupSide[g]];
                acc.TryGetValue(id, out var a);
                a.Pos += regionPos[topo.Rep[g]] * w;
                a.Push += rawPush[g] * w;
                a.W += w;
                acc[id] = a;
            }
            for (int side = 0; side < 2; side++)
            {
                var anchors = _anchors[side];
                var bone = _bone[side];
                var acc = _acc[side];
                Vector3 sum = Vector3.zero;
                _drop.Clear();
                foreach (int id in anchors.Sources) if (!acc.ContainsKey(id) || sources.Get(id) == null) _drop.Add(id);
                foreach (int id in _drop) anchors.End(id);
                if (bone == null) continue;
                foreach (var kv in acc)
                {
                    var src = sources.Get(kv.Key);
                    if (src == null) continue;
                    var centroid = kv.Value.Pos / kv.Value.W;
                    if (!anchors.Has(kv.Key))
                    {
                        anchors.Begin(kv.Key, src.InverseTransformPoint(centroid), bone.InverseTransformPoint(centroid));
                        continue;
                    }
                    var push = kv.Value.Push;
                    float pushForce = push.magnitude * forcePerPush;
                    var onSource = src.TransformPoint(anchors.SourceLocal(kv.Key));
                    var onBreast = bone.TransformPoint(anchors.BreastLocal(kv.Key));
                    var f = anchors.Force(kv.Key, onSource, onBreast, push, pushForce, grip, Stiffness, MaxForce, out var slip, out bool slipping);
                    if (slipping) anchors.SetBreastLocal(kv.Key, bone.InverseTransformPoint(slip));
                    sum += f;
                    Report.Add($"{(side == 0 ? "L" : "R")} {src.name}: drag {(onSource - (slipping ? slip : onBreast)).magnitude * 100f:F1} mm, force {f.magnitude:F4} / limit {Mathf.Min(grip * pushForce, MaxForce):F4}, {(slipping ? "slipping" : "stuck")}");
                }
                if (side == 0) extraL = sum; else extraR = sum;
            }
        }
    }
}
