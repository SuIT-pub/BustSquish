using System.Collections.Generic;
using BustSquish.Clothing;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    /// <summary>GarmentBinding.Follow/SkinUnder and GarmentCover.Lift are tuned for speed: on fabric over a dented dome they
    /// must give bit for bit what they gave before (sums taken from the code before the speed-up; the lift sums since the cover measures across the fabric).</summary>
    public class GarmentFollowGoldenTests
    {
        public static string Run(int seed)
        {
            var rnd = new System.Random(seed);
            float R(double lo, double hi) => (float)(lo + rnd.NextDouble() * (hi - lo));
            const int SW = 30, FW = 36;
            var c = new Vector3(0f, 0f, -0.6f);
            var skinPos = new Vector3[SW * SW]; var skinNrm = new Vector3[SW * SW];
            for (int j = 0; j < SW; j++)
                for (int i = 0; i < SW; i++)
                {
                    var dir = new Vector3((i - SW / 2) * 0.04f, (j - SW / 2) * 0.04f, 0.6f).normalized;
                    skinPos[j * SW + i] = c + dir; skinNrm[j * SW + i] = dir;
                }
            var fab = new Vector3[FW * FW];
            var tris = new List<int>();
            for (int j = 0; j < FW; j++)
                for (int i = 0; i < FW; i++)
                {
                    var dir = new Vector3((i - FW / 2) * 0.033f, (j - FW / 2) * 0.033f, 0.6f).normalized;
                    fab[j * FW + i] = c + dir * (1f + R(-0.01, 0.2));
                    if (i > 0 && j > 0) { int k = j * FW + i; tris.AddRange(new[] { k - FW - 1, k - FW, k, k - FW - 1, k, k - 1 }); }
                }
            var bind = GarmentBinding.Bind(fab, skinPos, skinNrm, 0.4f);
            var cover = GarmentCover.Build(fab, tris.ToArray(), skinPos, skinNrm, 0.4f);
            // A dent: skin pressed in around a point, by up to 50 mm.
            var dent = new Vector3[skinPos.Length]; var skinNow = new Vector3[skinPos.Length];
            var at = new Vector3(R(-0.3, 0.3), R(-0.3, 0.3), 0.4f);
            for (int s = 0; s < skinPos.Length; s++)
            {
                float d = (skinPos[s] - at).magnitude;
                dent[s] = d < 0.3f ? -skinNrm[s] * (0.5f * (1f - d / 0.3f)) : Vector3.zero;
                skinNow[s] = skinPos[s] + dent[s];
            }
            var off = new Vector3[fab.Length];
            bind.Follow(dent, off);
            double sf = 0, su = 0;
            var moved = new Vector3[fab.Length];
            for (int i = 0; i < fab.Length; i++)
            {
                sf += off[i].x * 1.1 + off[i].y * 1.3 + off[i].z * 1.7;
                moved[i] = fab[i] + off[i] * R(0.3, 1.2);
                if (!bind.IsBound(i)) continue;
                bind.SkinUnder(i, skinNow, skinNrm, out var p, out var n);
                su += p.x * 1.1 + p.y * 1.3 + p.z * 1.7 + n.x * 0.7 + n.y * 0.9 + n.z * 0.3;
            }
            var lift = new Vector3[fab.Length];
            int lifted = cover.Lift(moved, skinNow, skinNrm, 0.02f, lift, out float deepest);
            double sl = 0;
            foreach (var l in lift) sl += l.x * 1.1 + l.y * 1.3 + l.z * 1.7;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            return $"follow {sf.ToString("R", ic)} under {su.ToString("R", ic)} lifted {lifted} deepest {deepest.ToString("R", ic)} lift {sl.ToString("R", ic)}";
        }

        [Fact]
        public void WriteGolden()
        {
            var o = System.Environment.GetEnvironmentVariable("GOLDEN_OUT");
            if (o != null) System.IO.File.WriteAllText(o, Run(1) + "\n" + Run(2) + "\n" + Run(3));
        }

        [Theory]
        // Cover values since the search took the lower triangle on a tie (an edge two triangles share), whatever the
        // search order: before, the first one found. Lifts since a triangle turned against the skin's normal lifts along
        // the skin's normal (before: along its own, into the skin).
        [InlineData(1, "follow -29.706715316418567 under 608.96143987718426 lifted 15 deepest 0.0115238 lift 0.082399149287221")]
        [InlineData(2, "follow -21.531363058939217 under 618.16029776853929 lifted 15 deepest 0.0172119737 lift 0.1558109300317653")]
        [InlineData(3, "follow -27.187029971512668 under 613.27168663888 lifted 15 deepest 0.009429061 lift 0.18798667943936051")]
        public void DentedDome_GivesWhatItGaveBefore(int seed, string expected) => Assert.Equal(expected, Run(seed));
    }
}
