using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class SphereFitTests
    {
        // A butt cheek or breast is only seen from one side: the fit must recover the sphere from a cap of it.
        [Fact]
        public void RecoversSphere_FromCapOfPoints()
        {
            var c = new Vector3(1f, 2f, 3f); float r = 0.9f;
            var pts = new List<Vector3>();
            for (int i = 0; i <= 10; i++)
                for (int j = 0; j < 16; j++)
                {
                    float th = Mathf.Deg2Rad * 60f * i / 10f, ph = Mathf.PI * 2f * j / 16f;
                    pts.Add(c + r * new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)));
                }
            Assert.True(SphereFit.Fit(pts, out var fc, out float fr));
            Assert.True((fc - c).magnitude < 0.01f, "centre off by " + (fc - c).magnitude);
            Assert.True(Mathf.Abs(fr - r) < 0.01f, "radius " + fr);
        }

        [Fact]
        public void TooFewPoints_False()
        {
            Assert.False(SphereFit.Fit(new List<Vector3> { Vector3.zero, Vector3.one }, out _, out _));
        }
    }

    public class BodyHitTests
    {
        // The game's hit colliders standing for breasts, butt, thighs and hips stand out of the skin by up to 50 mm.
        [Theory]
        [InlineData("cf_hit_Siri_s_L", true)]
        [InlineData("cf_hit_Mune02_s_R", true)]
        [InlineData("cf_hit_LegUp01_s_L", true)]
        [InlineData("cf_hit_Kosi02_s", false)]
        [InlineData("cf_hit_Head", false)]
        [InlineData("cf_hit_ArmUp01_s_L", false)]
        [InlineData("Collider", false)]
        public void IsBodyHit(string name, bool expected) => Assert.Equal(expected, ColliderFilter.IsBodyHit(name));
    }
}
