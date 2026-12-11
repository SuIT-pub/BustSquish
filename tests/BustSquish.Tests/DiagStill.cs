using System;
using System.IO;
using System.Linq;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public partial class RealBodySolverTests
    {
        /// <summary>Dev: does the skin net come to rest when the same still pose is solved again and again?
        /// (env DIAG_STILL=out file). Per frame: the largest change of any offset since the frame before.</summary>
        [RealDataFact]
        public void DiagStill()
        {
            var o = Environment.GetEnvironmentVariable("DIAG_STILL");
            if (o == null) return;
            var sb = new System.Text.StringBuilder();
            foreach (var dump in new[] { "pose282.txt", "pose219.txt", "pose001.txt" })
            {
                var m = TestMeshes.RealBody();
                var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
                var s = new SkinSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side) };
                var off = new Vector3[t.Count]; var prev = new Vector3[t.Count];
                var (P, N, shapes, p) = ReadDump(dump);
                sb.AppendLine(dump);
                for (int f = 0; f < 80; f++)
                {
                    s.Solve(P, N, shapes, p, off);
                    float d = 0f; int at = -1;
                    for (int i = 0; i < off.Length; i++) { float x = (off[i] - prev[i]).magnitude; if (x > d) { d = x; at = i; } }
                    if (f >= 50) sb.AppendLine($"  f{f} max change {d * 100f:0.0000} mm at v{at} (offset {off[Math.Max(at, 0)].magnitude * 100f:0.00} mm)");
                    Array.Copy(off, prev, off.Length);
                }
            }
            File.WriteAllText(o, sb.ToString());
        }
    }
}
