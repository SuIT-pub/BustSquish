#if DEVTOOLS
using System.Collections.Generic;
using System.Linq;

namespace BustSquish.Unity
{
    /// <summary>Dev: why a still scene keeps solving. Counts, per tick, which of the still-scene conditions failed,
    /// and which bone / collider moved most (dev command <c>still</c>).</summary>
    internal static class StillDiag
    {
        public static int Resting, Ticks, NotSettled, Move, Shown, Pose, Shapes, Params, Still;
        private static readonly Dictionary<string, (int n, float max)> Bones = new Dictionary<string, (int, float)>();
        private static readonly Dictionary<string, (int n, float max)> Cols = new Dictionary<string, (int, float)>();

        public static void Count(SquishController c, bool settled, bool move, bool shown, bool pose, bool shapes, bool prm,
            string? bone, float boneDelta, int shape, float shapeDelta)
        {
            Ticks++;
            if (!settled) NotSettled++;
            if (!move) Move++;
            if (!shown) Shown++;
            if (pose) { Pose++; if (bone != null) Add(Bones, bone, boneDelta); }
            if (shapes) { Shapes++; if (shape >= 0) Add(Cols, c.WhyShapeName(shape), shapeDelta); }
            if (prm) Params++;
            if (settled && move && shown && !pose && !shapes && !prm) Still++;
        }

        private static void Add(Dictionary<string, (int n, float max)> d, string k, float v)
        {
            d.TryGetValue(k, out var e);
            d[k] = (e.n + 1, System.Math.Max(e.max, v));
        }

        private static readonly List<float> EaseGap = new List<float>(), MoveStep = new List<float>();
        public static void Gaps(float ease, float move) { EaseGap.Add(ease); MoveStep.Add(move); }
        private static string Pct(List<float> l)
        {
            if (l.Count == 0) return "-";
            var o = l.OrderBy(x => x).ToList();
            float P(double q) => o[(int)System.Math.Min(o.Count - 1, q * o.Count)] * 100f;
            return $"median {P(0.5):0.0000} p90 {P(0.9):0.0000} max {P(1):0.0000} mm";
        }

        private static readonly List<string> Frames = new List<string>();
        public static void Frame(int v, float tgt, float cur, int over01, int over1, UnityEngine.Vector3 ml, UnityEngine.Vector3 mr, int shapes)
        {
            if (Frames.Count < 40) Frames.Add($"v{v} t{tgt * 100f:0.00}/c{cur * 100f:0.00} n>{over01}/{over1} mL({ml.x * 100f:0.000},{ml.y * 100f:0.000},{ml.z * 100f:0.000}) mR({mr.x * 100f:0.000},{mr.y * 100f:0.000},{mr.z * 100f:0.000}) s{shapes}");
        }
        public static string FrameLog() => string.Join("\n", Frames);

        public static void Reset()
        {
            Frames.Clear();
            EaseGap.Clear(); MoveStep.Clear();
            Resting = Ticks = NotSettled = Move = Shown = Pose = Shapes = Params = Still = 0;
            Bones.Clear(); Cols.Clear();
        }

        public static string Report()
        {
            string Top(Dictionary<string, (int n, float max)> d) => string.Join(", ", d.OrderByDescending(e => e.Value.n).Take(6)
                .Select(e => $"{e.Key} {e.Value.n}x max {e.Value.max * 100f:0.0000} mm"));
            return $"ticks {Ticks}, resting {Resting}, still {Still}; not settled {NotSettled}, move {Move}, shown {Shown}, pose {Pose}, shapes {Shapes}, params {Params}"
                + $" | dent target-shown {Pct(EaseGap)} | move step {Pct(MoveStep)}" + $" | bones: {Top(Bones)} | colliders: {Top(Cols)}";
        }
    }
}
#endif
