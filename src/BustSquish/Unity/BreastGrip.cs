using System.Collections.Generic;
using AIChara;
using BustSquish.Core;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Grip per breast: each touching source holds the breast by static friction (see <see cref="GripAnchors"/>).
    /// Both anchors are taken on the source and on the chest (cf_J_Spine03), not on the breast: the drag is how far the
    /// hand moved over the body since it touched, so the grip never reacts to the breast's own movement (no feedback
    /// loop, no ringing) and pulls nothing while the hand rests. The result is a force per side, added to that side's
    /// share in <see cref="BreastForce"/>.</summary>
    internal sealed class BreastGrip
    {
        /// <summary>Friction coefficient at Grip 1 (tuned in game).</summary>
        public const float FrictionAtFullGrip = 4f;
        /// <summary>Furthest one source carries the breast, in world units (1.5 cm).</summary>
        public const float MaxCarry = 0.15f;

        private struct Acc { public Vector3 Pos, Push; public float W, D, FD, AD; }

        private readonly GripAnchors[] _anchors = { new GripAnchors(), new GripAnchors() };
        private readonly Dictionary<int, Acc>[] _acc = { new Dictionary<int, Acc>(), new Dictionary<int, Acc>() };
        private readonly List<int> _drop = new List<int>();
        public readonly List<string> Report = new List<string>();
        public Transform? Chest { get; private set; }
        /// <summary>The breasts' base bones (cf_J_Mune00_L/R, not moved by physics): forward = out of the chest wall.</summary>
        public readonly Transform?[] Base = new Transform?[2];

        public bool Active => _anchors[0].Count > 0 || _anchors[1].Count > 0;

        public void Find(ChaControl cha)
        {
            foreach (var t in cha.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "cf_J_Spine03") Chest = t;
                else if (t.name == "cf_J_Mune00_L") Base[0] = t;
                else if (t.name == "cf_J_Mune00_R") Base[1] = t;
            }
        }

        public void Clear()
        {
            _anchors[0].Clear();
            _anchors[1].Clear();
            Report.Clear();
        }

        /// <param name="spring">Breast spring (force per unit of movement): with it as grip stiffness the breast follows
        /// the hand one to one until it slips.</param>
        public void Update(Vector3[] rawPush, int[] rawShape, IReadOnlyList<Shape> shapes, Vector3[] regionPos, RegionTopology topo,
            float[] follow, byte[] groupSide, GripSources sources, float giveWay, float spring, float grip,
            out Vector3 extraL, out Vector3 extraR)
        {
            extraL = extraR = Vector3.zero;
            Report.Clear();
            var chest = Chest;
            if (grip <= 0f || giveWay <= 0f || chest == null) { Clear(); return; }
            float mu = grip * FrictionAtFullGrip;
            float maxForce = spring * MaxCarry;
            _acc[0].Clear(); _acc[1].Clear();
            for (int g = 0; g < rawShape.Length; g++)
            {
                int si = rawShape[g];
                if (si < 0) continue;
                int id = shapes[si].SourceId;
                if (id == 0) continue;
                float m = rawPush[g].magnitude;
                float w = topo.Area[g] * follow[g];
                if (w <= 0f || m <= 0f) continue;
                var acc = _acc[groupSide[g]];
                acc.TryGetValue(id, out var a);
                a.Pos += regionPos[topo.Rep[g]] * w;
                a.W += w;
                a.Push += rawPush[g] * (w * m); // the contact's real depth: how hard the hand presses the skin
                a.D += w * m;
                a.FD += follow[g] * topo.Area[g] * m; // depth-weighted follow of the contact
                a.AD += topo.Area[g] * m;
                acc[id] = a;
            }
            for (int side = 0; side < 2; side++)
            {
                var anchors = _anchors[side];
                var acc = _acc[side];
                Vector3 sum = Vector3.zero;
                _drop.Clear();
                foreach (int id in anchors.Sources) if (!acc.ContainsKey(id) || sources.Get(id) == null) _drop.Add(id);
                foreach (int id in _drop) anchors.End(id);
                foreach (var kv in acc)
                {
                    var src = sources.Get(kv.Key);
                    if (src == null) continue;
                    var centroid = kv.Value.Pos / kv.Value.W;
                    if (!anchors.Has(kv.Key))
                    {
                        anchors.Begin(kv.Key, src.InverseTransformPoint(centroid), chest.InverseTransformPoint(centroid));
                        continue;
                    }
                    var depth = kv.Value.Push / kv.Value.D;
                    float pushForce = BreastPush.TargetForce(depth.magnitude, giveWay, spring);
                    var onSource = src.TransformPoint(anchors.SourceLocal(kv.Key));
                    var onChest = chest.TransformPoint(anchors.BreastLocal(kv.Key));
                    var f = anchors.Force(kv.Key, onSource, onChest, depth, pushForce, mu, spring, maxForce, out var slip, out bool slipping);
                    if (slipping) anchors.SetBreastLocal(kv.Key, chest.InverseTransformPoint(slip));
                    // Friction on skin that follows the breast by f pulls the breast by f of it, the rest pulls the chest
                    // skin (an upper arm resting on the flank barely holds the breast). When it slips does not change.
                    f *= kv.Value.AD > 0f ? kv.Value.FD / kv.Value.AD : 0f;
                    sum += f;
                    Report.Add($"{(side == 0 ? "L" : "R")} {src.name}: moved {(onSource - (slipping ? slip : onChest)).magnitude * 100f:F1} mm, force {f.magnitude:F4} / limit {Mathf.Min(mu * pushForce, maxForce):F4}, {(slipping ? "slipping" : "stuck")}");
                }
                if (side == 0) extraL = sum; else extraR = sum;
            }
        }
    }
}
