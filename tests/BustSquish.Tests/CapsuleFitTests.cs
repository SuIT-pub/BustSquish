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

        // The upper arm meets the torso in the armpit: a capsule from the shoulder joint touches the torso skin there in
        // every pose, so its contact (and its grip) never ends. The capsule starts a quarter down the upper arm.
        [Fact]
        public void UpperArmStart_ClearsTheArmpit()
        {
            var shoulder = new Vector3(0, 0, 0); var elbow = new Vector3(0, -2.6f, 0); // 26 cm upper arm
            var start = CapsuleFit.UpperArmStart(shoulder, elbow);
            Assert.True((start - new Vector3(0, -0.65f, 0)).magnitude < 1e-5f, start.ToString("F4"));
            var armpitSkin = new Vector3(0.2f, -0.2f, 0); // torso skin 2 cm beside the joint, 2 cm below it
            Assert.False(new CapsuleShape(start, elbow, 0.26f).Push(armpitSkin, 0f, out _));
            Assert.True(new CapsuleShape(shoulder, elbow, 0.26f).Push(armpitSkin, 0f, out _)); // the old capsule did
        }
    }
}
