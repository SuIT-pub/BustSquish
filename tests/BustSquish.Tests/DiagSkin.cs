using System;
using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;
namespace BustSquish.Tests
{
    public partial class RealBodySolverTests
    {
        private delegate bool SolveFn(Vector3[] P, Vector3[] N, IReadOnlyList<Shape> shapes, SquishParams p, Vector3[] off);

        private static SolveFn MakeSolver(string kind, TestMesh m, RegionTopology t)
        {
            if (kind == "old") { var s = new SquishSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) }; return s.Solve; }
            var k = new SkinSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
            return k.Solve;
        }

        private static string RunScenario(string kind, string scen, out double ms)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var solve = MakeSolver(kind, m, t);
            var off = new Vector3[t.Count];
            var frames = new List<(Vector3[] pos, Vector3[] nrm, List<Shape> shapes, SquishParams p)>();
            int hold;
            if (scen.EndsWith(".gz")) { frames = ReadRecording(scen); hold = 30; }
            else { frames.Add(ReadDump(scen)); hold = 60; }
            System.Array.Clear(SkinSolver.SectionTicks, 0, 5); SkinSolver.CandTotal = SkinSolver.PushTotal = SkinSolver.BehindTotal = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                var (P, N, shapes, p) = frames[i];
                int reps = i == 0 || i == frames.Count - 1 ? hold : 1;
                for (int r = 0; r < reps; r++) { solve(P, N, shapes, p, off); n++; }
            }
            ms = sw.Elapsed.TotalMilliseconds / n;
            var sec = string.Join(" ", System.Array.ConvertAll(SkinSolver.SectionTicks, x => (x * 1000.0 / System.Diagnostics.Stopwatch.Frequency / n).ToString("F2")));
            int[] torn = new int[2], folded = new int[2];
            var (PL, _, SL, pl) = frames[frames.Count - 1];
            double sum = 0; foreach (var o in off) sum += (double)o.x * 1.1 + (double)o.y * 1.3 + (double)o.z * 1.7;
            int inside = 0; float deepIn = 0f, maxOff = 0f;
            for (int v = 0; v < PL.Length; v++)
            {
                if (m.Mask[v] <= 0f) continue;
                var x = PL[v] + off[v];
                maxOff = Mathf.Max(maxOff, off[v].magnitude);
                foreach (var sh in SL)
                    if (sh.Push(x, 0f, out var tt)) { float d = (tt - x).magnitude; if (d > 0.02f) { inside++; deepIn = Mathf.Max(deepIn, d); } break; }
            }
            return Measure(m, t, PL, off, out _, out _, out _, torn, folded) + $" | inside>2mm {inside} (deepest {deepIn * 100:F0} mm), max offset {maxOff * 100:F0} mm | near/smooth/collide/stretch/out {sec} | sum {sum:R} | cand {SkinSolver.CandTotal / n} push {SkinSolver.PushTotal / n} behind {SkinSolver.BehindTotal / n}";
        }

        [Fact]
        public void DiagSkin()
        {
            var o = Environment.GetEnvironmentVariable("DIAG_SKIN");
            if (o == null) return;
            var kinds = (Environment.GetEnvironmentVariable("DIAG_KINDS") ?? "old,new").Split(',');
            var sb = new System.Text.StringBuilder();
            foreach (var scen in new[] { "pose276to282.rec.gz", "pose282to001to282.rec.gz", "pose001to219.rec.gz", "pose271to219.rec.gz", "pose282.txt", "pose219.txt", "pose001.txt", "pose271after219.txt", "overlap_dup.txt" })
                foreach (var kind in kinds)
                {
                    var msg = RunScenario(kind, scen, out double ms);
                    sb.AppendLine($"{scen,-26} {kind}: {ms:F2} ms  {msg.Replace("worst stretch", "w").Replace(" from its nipple", "")}");
                }
            System.IO.File.WriteAllText(o, sb.ToString());
        }
    }
}
