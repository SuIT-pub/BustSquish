using System.Collections.Generic;
using BustSquish.Clothing;
using UnityEngine;
using Xunit;
using Xunit.Abstractions;

namespace BustSquish.Tests
{
    /// <summary>The garment's search for skin under it (binding) and fabric over the skin (cover) on a thigh-like surface as
    /// fine as BustSquish's finer mesh: the same result as one search over everything, and quick.</summary>
    public class GarmentSearchTests
    {
        private readonly ITestOutputHelper _o;
        public GarmentSearchTests(ITestOutputHelper o) { _o = o; }

        /// <summary>A cylinder around y (radius r, height h), points every <paramref name="step"/>, a little noise; with its
        /// outward normals and triangles.</summary>
        private static void Cylinder(float r, float h, float step, int seed, out Vector3[] pos, out Vector3[] nrm, out int[] tris)
        {
            var rnd = new System.Random(seed);
            int around = Mathf.CeilToInt(2f * Mathf.PI * r / step), up = Mathf.CeilToInt(h / step) + 1;
            pos = new Vector3[around * up]; nrm = new Vector3[pos.Length];
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    float a = (i + (float)rnd.NextDouble() * 0.3f) / around * 2f * Mathf.PI;
                    float rr = r * (1f + 0.03f * Mathf.Sin(j * 0.7f) + 0.01f * (float)rnd.NextDouble());
                    pos[j * around + i] = new Vector3(Mathf.Cos(a) * rr, j * step + (float)rnd.NextDouble() * step * 0.2f, Mathf.Sin(a) * rr);
                    nrm[j * around + i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                }
            var t = new List<int>();
            for (int j = 0; j + 1 < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = j * around + i, b = j * around + (i + 1) % around, c = a + around, d = b + around;
                    t.AddRange(new[] { a, c, b, b, c, d });
                }
            tris = t.ToArray();
        }

        private const float Reach = 0.4f; // as the garments use (40 mm)

        private static void Thigh(out Vector3[] skin, out Vector3[] skinN, out Vector3[] fabric, out int[] fabricTris)
        {
            Cylinder(0.7f, 2.4f, 0.055f, 1, out skin, out skinN, out _);       // ~4500 skin points, 5.5 mm apart
            Cylinder(0.73f, 2.2f, 0.065f, 2, out fabric, out _, out fabricTris); // ~3600 fabric vertices, 3 mm out
        }

        [Fact]
        public void Binding_SameAsSearchingEverything()
        {
            Thigh(out var skin, out var skinN, out var fabric, out _);
            var grid = GarmentBinding.Bind(fabric, skin, skinN, Reach);
            var all = GarmentBinding.Bind(fabric, skin, skinN, Reach, cell: 100f);
            for (int i = 0; i < fabric.Length; i++)
            {
                Assert.Equal(all.Height(i), grid.Height(i));
                for (int k = 0; k < GarmentBinding.PerVertex; k++)
                {
                    Assert.Equal(all.SkinIndex(i, k), grid.SkinIndex(i, k));
                    Assert.Equal(all.SkinWeight(i, k), grid.SkinWeight(i, k));
                }
            }
        }

        [Fact]
        public void Cover_SameAsSearchingEverything()
        {
            Thigh(out var skin, out var skinN, out var fabric, out var tris);
            var grid = GarmentCover.Build(fabric, tris, skin, skinN, Reach);
            var all = GarmentCover.Build(fabric, tris, skin, skinN, Reach, cell: 100f);
            int has = 0;
            for (int s = 0; s < skin.Length; s++)
            {
                Assert.Equal(all.Tri(s), grid.Tri(s));
                Assert.Equal(all.Height(s), grid.Height(s));
                if (grid.Has(s)) has++;
            }
            Assert.True(has > skin.Length / 2);
        }

        /// <summary>The golden tests' dome: skin on an exactly symmetric grid, so many skin points lie exactly as far
        /// from a fabric vertex (ties).</summary>
        private static void Dome(int seed, out Vector3[] skin, out Vector3[] skinN, out Vector3[] fabric, out int[] tris)
        {
            var rnd = new System.Random(seed);
            const int SW = 30, FW = 36;
            var c = new Vector3(0f, 0f, -0.6f);
            skin = new Vector3[SW * SW]; skinN = new Vector3[SW * SW];
            for (int j = 0; j < SW; j++)
                for (int i = 0; i < SW; i++)
                {
                    var dir = new Vector3((i - SW / 2) * 0.04f, (j - SW / 2) * 0.04f, 0.6f).normalized;
                    skin[j * SW + i] = c + dir; skinN[j * SW + i] = dir;
                }
            fabric = new Vector3[FW * FW];
            var t = new List<int>();
            for (int j = 0; j < FW; j++)
                for (int i = 0; i < FW; i++)
                {
                    var dir = new Vector3((i - FW / 2) * 0.033f, (j - FW / 2) * 0.033f, 0.6f).normalized;
                    fabric[j * FW + i] = c + dir * (1f + (float)(-0.01 + rnd.NextDouble() * 0.21));
                    if (i > 0 && j > 0) { int k = j * FW + i; t.AddRange(new[] { k - FW - 1, k - FW, k, k - FW - 1, k, k - 1 }); }
                }
            tris = t.ToArray();
        }

        [Theory, InlineData(1), InlineData(2), InlineData(3)]
        public void Dome_BindingAndCover_SameAsSearchingEverything(int seed)
        {
            Dome(seed, out var skin, out var skinN, out var fabric, out var tris);
            var bg = GarmentBinding.Bind(fabric, skin, skinN, Reach);
            var ba = GarmentBinding.Bind(fabric, skin, skinN, Reach, cell: 100f);
            for (int i = 0; i < fabric.Length; i++)
                for (int k = 0; k < GarmentBinding.PerVertex; k++)
                    Assert.Equal(ba.SkinIndex(i, k), bg.SkinIndex(i, k));
            var cg = GarmentCover.Build(fabric, tris, skin, skinN, Reach);
            var ca = GarmentCover.Build(fabric, tris, skin, skinN, Reach, cell: 100f);
            for (int s = 0; s < skin.Length; s++) Assert.Equal(ca.Tri(s), cg.Tri(s));
        }

        [Fact]
        public void Binding_LooseFabric_SameAndQuick()
        {
            // Wide trouser legs: most of the fabric 5 to 9 cm off the thigh, out of reach.
            Cylinder(0.7f, 2.4f, 0.055f, 1, out var skin, out var skinN, out _);
            Cylinder(1.4f, 2.2f, 0.065f, 3, out var fabric, out _, out _);
            var grid = GarmentBinding.Bind(fabric, skin, skinN, Reach);
            var all = GarmentBinding.Bind(fabric, skin, skinN, Reach, cell: 100f);
            for (int i = 0; i < fabric.Length; i++) Assert.Equal(all.SkinIndex(i, 0), grid.SkinIndex(i, 0));
            double best = double.MaxValue;
            var sw = new System.Diagnostics.Stopwatch();
            for (int run = 0; run < 5; run++) { sw.Restart(); GarmentBinding.Bind(fabric, skin, skinN, Reach); best = System.Math.Min(best, sw.Elapsed.TotalMilliseconds); }
            _o.WriteLine($"loose: {fabric.Length} fabric on {skin.Length} skin: bind {best:0.0} ms");
            Assert.True(best < 5.0, $"bind {best:0.0} ms"); // searching every ring took 64 ms here
        }

        [Fact]
        public void BindingAndCover_Quick()
        {
            Thigh(out var skin, out var skinN, out var fabric, out var tris);
            GarmentBinding.Bind(fabric, skin, skinN, Reach); GarmentCover.Build(fabric, tris, skin, skinN, Reach); // warm up
            // Best of five (other tests run alongside); the searches over a 3x3x3 block of reach-sized cells took 27 and
            // 16 ms here, about four times that in the game's Mono.
            double bind = double.MaxValue, cover = double.MaxValue;
            var sw = new System.Diagnostics.Stopwatch();
            for (int run = 0; run < 5; run++)
            {
                sw.Restart(); GarmentBinding.Bind(fabric, skin, skinN, Reach); bind = System.Math.Min(bind, sw.Elapsed.TotalMilliseconds);
                sw.Restart(); GarmentCover.Build(fabric, tris, skin, skinN, Reach); cover = System.Math.Min(cover, sw.Elapsed.TotalMilliseconds);
            }
            _o.WriteLine($"{fabric.Length} fabric on {skin.Length} skin: bind {bind:0.0} ms, cover {cover:0.0} ms");
            Assert.True(bind < 12.0, $"bind {bind:0.0} ms");
            Assert.True(cover < 12.0, $"cover {cover:0.0} ms");
        }
    }
}
