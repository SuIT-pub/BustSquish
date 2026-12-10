using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    /// <summary>How far a sleeve or glove lies out from the arm's skin: the arm capsules grow by it, so the breast is
    /// pressed by the fabric's surface, not by the bare arm inside it.</summary>
    public class ClothThicknessTests
    {
        private static readonly Vector3 A = Vector3.zero, B = new Vector3(0, 0, 2f);

        /// <summary>Points on a cylinder of radius r around A..B, between t0 and t1 (share of the length).</summary>
        private static List<Vector3> Tube(float r, float t0, float t1, int n = 400, int seed = 5)
        {
            var rnd = new System.Random(seed);
            var pts = new List<Vector3>();
            for (int i = 0; i < n; i++)
            {
                float t = (t0 + (float)rnd.NextDouble() * (t1 - t0)) * 2f;
                float ang = (float)(rnd.NextDouble() * System.Math.PI * 2);
                float rr = r + ((float)rnd.NextDouble() * 2f - 1f) * 0.005f;
                pts.Add(new Vector3(Mathf.Cos(ang) * rr, Mathf.Sin(ang) * rr, t));
            }
            return pts;
        }

        [Fact]
        public void SleeveOverTheWholeArm_ItsDistanceFromTheSkin() =>
            Assert.InRange(CapsuleFit.ClothThickness(A, B, Tube(0.25f, 0f, 1f), Tube(0.33f, 0f, 1f, seed: 9)), 0.075f, 0.085f);

        [Fact]
        public void SleeveOverLessThanHalfTheArm_Nothing() =>
            Assert.Equal(0f, CapsuleFit.ClothThickness(A, B, Tube(0.25f, 0f, 1f), Tube(0.33f, 0f, 0.35f, seed: 9)));

        [Fact]
        public void SleeveOverHalfTheArm_Counts() =>
            Assert.InRange(CapsuleFit.ClothThickness(A, B, Tube(0.25f, 0f, 1f), Tube(0.33f, 0.4f, 1f, seed: 9)), 0.075f, 0.085f);

        [Fact]
        public void TightFabric_Nothing() =>
            Assert.Equal(0f, CapsuleFit.ClothThickness(A, B, Tube(0.25f, 0f, 1f), Tube(0.245f, 0f, 1f, seed: 9)));

        [Fact]
        public void WideSleeve_AtMostTheLimit() =>
            Assert.Equal(CapsuleFit.MaxClothThickness, CapsuleFit.ClothThickness(A, B, Tube(0.25f, 0f, 1f), Tube(0.9f, 0f, 1f, seed: 9)));

        [Fact]
        public void NoFabric_Nothing() =>
            Assert.Equal(0f, CapsuleFit.ClothThickness(A, B, Tube(0.25f, 0f, 1f), new List<Vector3>()));
    }
}
