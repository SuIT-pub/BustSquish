using System;
using System.Linq;
using BustSquish.Core;
using UnityEngine;
using Xunit;
namespace BustSquish.Tests
{
    public partial class RealBodySolverTests
    {
        /// <summary>Dev: per frame of a recording (env DIAG_FRAMES=file.rec.gz, DIAG_OUT=report), solved once per frame as
        /// in the game: skin inside colliders, skin at the depth limit, and skin that flipped side (pop-through).</summary>
        [Fact]
        public void DiagFrames()
        {
            var file = Environment.GetEnvironmentVariable("DIAG_FRAMES");
            if (file == null) return;
            var kind = Environment.GetEnvironmentVariable("DIAG_KINDS") ?? "new";
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var solve = MakeSolver(kind, m, t);
            var off = new Vector3[t.Count]; var prev = new Vector3[t.Count];
            var frames = ReadRecording(file);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < frames.Count; i++)
            {
                var (P, N, shapes, p) = frames[i];
                int reps = i == 0 ? 30 : 1;
                var md = Environment.GetEnvironmentVariable("DIAG_MAXDEPTH");
                if (md != null) p.MaxDepth = float.Parse(md, System.Globalization.CultureInfo.InvariantCulture);
                for (int r = 0; r < reps; r++) solve(P, N, shapes, p, off);
                int[] inside = new int[2], limit = new int[2], flip = new int[2]; float[] deep = new float[2], maxOff = new float[2];
                for (int v = 0; v < P.Length; v++)
                {
                    if (m.Mask[v] <= 0f) continue;
                    int sd = m.Side[v] == 0 ? 0 : 1;
                    var x = P[v] + off[v];
                    float mo = off[v].magnitude;
                    maxOff[sd] = Mathf.Max(maxOff[sd], mo);
                    if (mo > p.MaxDepth * 0.98f) limit[sd]++;
                    if (i > 0 && prev[v].magnitude > 0.03f && mo > 0.03f && Vector3.Dot(prev[v], off[v]) < 0f) flip[sd]++;
                    foreach (var sh in shapes)
                        if (sh.Push(x, 0f, out var tt)) { float d = (tt - x).magnitude; if (d > 0.02f) { inside[sd]++; deep[sd] = Mathf.Max(deep[sd], d); } break; }
                    prev[v] = off[v];
                }
                int[] torn = new int[2], folded = new int[2];
                Measure(m, t, P, off, out _, out _, out _, torn, folded);
                sb.AppendLine($"f{i:D3} " + string.Join(" | ", new[] { 0, 1 }.Select(s =>
                    $"{(s == 0 ? "L" : "R")} in {inside[s],4} ({deep[s] * 100,3:F0}mm) lim {limit[s],4} flip {flip[s],4} max {maxOff[s] * 100,3:F0} torn {torn[s],3} fold {folded[s],3}")));
            }
            {
                var (P, _, shapes, p) = frames[frames.Count - 1];
                for (int v = 0; v < P.Length; v++)
                {
                    if (m.Mask[v] <= 0f) continue;
                    var x = P[v] + off[v];
                    for (int s = 0; s < shapes.Count; s++)
                        if (shapes[s].Push(x, 0f, out var tt) && (tt - x).magnitude > 0.02f)
                        { sb.AppendLine($"in v{v} side {m.Side[v]} mask {m.Mask[v]:F2} off {off[v].magnitude * 100:F0}mm depth {(tt - x).magnitude * 100:F0}mm shape {s} {shapes[s].GetType().Name} src {shapes[s].SourceId} part {shapes[s].Part}"); break; }
                }
            }
            System.IO.File.WriteAllText(Environment.GetEnvironmentVariable("DIAG_OUT") ?? "diagframes.txt", sb.ToString());
        }
    }
}
