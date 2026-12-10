using System.Collections.Generic;
using BustSquish.Core;
using BustSquish.Clothing;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    /// <summary>GarmentCollide is tuned for speed: on a busy scene (fabric over a dome, a hand of capsules on and under it)
    /// it must give bit for bit what it gave before (sums of every push and of PressUnder answers, taken from the code
    /// before the speed-up).</summary>
    public class GarmentCollideGoldenTests
    {
        public static string Run(int seed)
        {
            var rnd = new System.Random(seed);
            float R(double lo, double hi) => (float)(lo + rnd.NextDouble() * (hi - lo));
            const int W = 40;
            int n = W * W;
            var pos = new Vector3[n]; var skin = new Vector3[n]; var nrm = new Vector3[n]; var bound = new bool[n];
            var ea = new List<int>(); var eb = new List<int>();
            for (int j = 0; j < W; j++)
                for (int i = 0; i < W; i++)
                {
                    int k = j * W + i;
                    float x = (i - W / 2) * 0.03f, y = (j - W / 2) * 0.03f;
                    // Skin: a dome of radius 1 around (0, 0, -0.6); fabric 0..25 mm above it.
                    var c = new Vector3(0f, 0f, -0.6f);
                    var dir = new Vector3(x, y, 0.6f).normalized;
                    skin[k] = c + dir;
                    nrm[k] = rnd.NextDouble() < 0.05 ? Vector3.zero : dir;
                    pos[k] = skin[k] + dir * R(0, 0.25);
                    bound[k] = rnd.NextDouble() > 0.03;
                    if (i > 0) { ea.Add(k - 1); eb.Add(k); }
                    if (j > 0) { ea.Add(k - W); eb.Add(k); }
                }
            var gc = new GarmentCollide(n, ea.ToArray(), eb.ToArray());
            var shapes = new List<Shape>();
            for (int s = 0; s < 30; s++)
            {
                var a = new Vector3(R(-0.6, 0.6), R(-0.6, 0.6), R(0.3, 0.55));
                var b = a + new Vector3(R(-0.3, 0.3), R(-0.3, 0.3), R(-0.05, 0.05));
                Shape sh = new CapsuleShape(a, b, R(0.05, 0.12));
                if (s % 7 == 0) { var g = new GrownShape(); g.Set(sh, 0.02f); sh = g; }
                if (s % 11 == 0) sh = new SphereShape(a, R(0.05, 0.15));
                shapes.Add(sh);
            }
            var push = new Vector3[n];
            int hits = gc.Collide(pos, skin, nrm, bound, 0.02f, shapes, 0.15f, push);
            double sum = 0;
            for (int k = 0; k < n; k++) sum += push[k].x * 1.1 + push[k].y * 1.3 + push[k].z * 1.7 + k * 1e-3 * push[k].magnitude;
            int under = 0; double us = 0;
            for (int k = 0; k < n; k += 7)
            {
                if (nrm[k] == Vector3.zero) continue;
                var q = pos[k] + push[k] + nrm[k] * 0.05f;
                float h = Vector3.Dot(q - skin[k], nrm[k]);
                if (gc.PressUnder(q, nrm[k], h, 0.02f, shapes, out float t)) { under++; us += t; }
            }
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            return $"hits {hits} sum {sum.ToString("R", ic)} under {under} {us.ToString("R", ic)}";
        }

        [Fact]
        public void WriteGolden()
        {
            var o = System.Environment.GetEnvironmentVariable("GOLDEN_OUT");
            if (o != null) System.IO.File.WriteAllText(o, Run(1) + "\n" + Run(2) + "\n" + Run(3));
        }

        [Theory]
        [InlineData(1, "hits 319 sum -23.476978939990339 under 51 2.6192520596086979")]
        [InlineData(2, "hits 407 sum -31.218452868907921 under 63 3.2179428227245808")]
        [InlineData(3, "hits 286 sum -21.289931113962005 under 49 2.7617821730673313")]
        public void BusyScene_GivesWhatItGaveBefore(int seed, string expected) => Assert.Equal(expected, Run(seed));
    }
}
