using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public partial class RealBodySolverTests
    {
        /// <summary>The solver tests only the shapes near each skin point (a speed-up): it must give exactly what testing
        /// every shape gives, on a still pose and over recorded pose changes (sub-steps, colliders arriving).</summary>
        [RealDataTheory]
        [InlineData("pose282.txt")]
        [InlineData("overlap_dup.txt")]
        [InlineData("pose282to001to282.rec.gz")]
        [InlineData("pose271to219.rec.gz")]
        public void NearShapesOnly_GivesTheSameDentAsEveryShape(string scen)
        {
            var a = Offsets(scen, nearOnly: true);
            var b = Offsets(scen, nearOnly: false);
            Assert.Equal(b.Length, a.Length);
            for (int i = 0; i < a.Length; i++) Assert.True(a[i] == b[i], $"vertex {i}: {a[i]:F6} vs {b[i]:F6}");
        }

        private static Vector3[] Offsets(string scen, bool nearOnly)
        {
            var m = TestMeshes.RealBody();
            var t = RegionTopology.Build(m.Pos, m.Tris, m.Region);
            var s = new SkinSolver(t, m.Mask) { GroupSide = BreastPush.GroupSides(t, m.Side), NearShapesOnly = nearOnly };
            var frames = scen.EndsWith(".gz") ? ReadRecording(scen) : new List<(Vector3[], Vector3[], List<Shape>, SquishParams)> { ReadDump(scen) };
            var off = new Vector3[t.Count];
            foreach (var (P, N, shapes, p) in frames)
                for (int r = 0; r < 3; r++) s.Solve(P, N, shapes, p, off);
            return off;
        }
    }
}
