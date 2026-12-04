using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class CapsuleFitTests
    {
        private static readonly Vector3 A = Vector3.zero, B = new Vector3(0, 0, 2f);

        private static List<Vector3> Cylinder(float r, float noise, int n, int seed = 3)
        {
            var rnd = new System.Random(seed);
            var pts = new List<Vector3>();
            for (int i = 0; i < n; i++)
            {
                float t = (float)rnd.NextDouble() * 2f;
                float ang = (float)(rnd.NextDouble() * System.Math.PI * 2);
                float rr = r + ((float)rnd.NextDouble() * 2f - 1f) * noise;
                pts.Add(new Vector3(Mathf.Cos(ang) * rr, Mathf.Sin(ang) * rr, t));
            }
            return pts;
        }

        [Fact]
        public void Radius_OfNoisyCylinder() =>
            Assert.InRange(CapsuleFit.Radius(A, B, Cylinder(0.3f, 0.01f, 400)), 0.29f, 0.30f);

        [Fact]
        public void Radius_IgnoresPointsBeyondEnds()
        {
            var pts = Cylinder(0.3f, 0.01f, 400);
            float before = CapsuleFit.Radius(A, B, pts);
            for (int i = 0; i < 300; i++) pts.Add(new Vector3(1f, 0, 2.5f + i * 0.001f));
            Assert.Equal(before, CapsuleFit.Radius(A, B, pts), 5);
        }

        [Fact]
        public void Radius_TooFewPoints_Zero() =>
            Assert.Equal(0f, CapsuleFit.Radius(A, B, Cylinder(0.3f, 0f, 7)));
    }
}
