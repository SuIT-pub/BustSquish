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
        }

        private static readonly Dictionary<int, Hand[]> Cache = new Dictionary<int, Hand[]>();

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
            Cache[id] = hands;
            return hands;
        }

        public static int Count(ChaControl chara)
        {
            int n = 0;
            foreach (var h in HandsOf(chara)) n += h.Segments.Length * 3 + 2;
            return n;
        }

        /// <summary>Adds the capsules of <paramref name="chara"/>'s hands that reach into <paramref name="area"/>.</summary>
        public static void Collect(ChaControl chara, float radius, Box3 area, ShapePool pool, List<Shape> into, GripSources? sources = null)
        {
            foreach (var h in HandsOf(chara))
            {
                if (h.Wrist == null) continue;
                var wp = h.Wrist.position;
                // A hand is at most ~2.5 units (25 cm) long: skip it when its whole reach misses the area.
                if (!area.Overlaps(new Box3(wp, wp).Expanded(2.5f))) continue;
                Transform? index01 = null, little01 = null;
                int first = into.Count, part = 0;
                foreach (var seg in h.Segments)
                {
                    for (int k = 0; k + 1 < seg.Length; k++) Add(seg[k].position, seg[k + 1].position, radius, area, pool, into, part++);
                    var last = seg[seg.Length - 1].position;
                    var prev = seg[seg.Length - 2].position;
                    Add(last, last + (last - prev) * 0.7f, radius * 0.9f, area, pool, into, part++);
                    if (seg[0].name.Contains("Index")) index01 = seg[0];
                    if (seg[0].name.Contains("Little")) little01 = seg[0];
                }
                if (index01 != null) Add(wp, index01.position, radius * 1.6f, area, pool, into, part++);
                if (little01 != null) Add(wp, little01.position, radius * 1.6f, area, pool, into, part++);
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
            into.Add(c);
        }
    }
}
