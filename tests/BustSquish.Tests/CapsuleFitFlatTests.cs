using System.Collections.Generic;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class CapsuleFitFlatTests
    {
        /// <summary>Skin of a tube along x (0..1) with an elliptic section: half width <paramref name="w"/> along y,
        /// half thickness <paramref name="h"/> along z, its middle at (y, z) = <paramref name="centre"/>.</summary>
        private static List<Vector3> Tube(float w, float h, Vector2 centre)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i <= 20; i++)
                for (int k = 0; k < 48; k++)
                {
                    float a = k * Mathf.PI * 2f / 48f;
                    pts.Add(new Vector3(i / 20f, centre.x + w * Mathf.Cos(a), centre.y + h * Mathf.Sin(a)));
                }
            return pts;
        }

        /// <summary>How far each skin point lies outside the fitted twin capsules (negative: the capsule sticks out).</summary>
        private static (float min, float max) Clearance(List<Vector3> skin, Vector3 a, Vector3 b, Vector3 shift, Vector3 spread, float r)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in skin)
            {
                if (p.x < 0.1f || p.x > 0.9f) continue;
                float d = Mathf.Min(Seg(p, a + shift + spread, b + shift + spread), Seg(p, a + shift - spread, b + shift - spread)) - r;
                lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d);
            }
            return (lo, hi);
        }

        private static float Seg(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        // A flat forearm (60 x 40 mm) whose bone runs off its middle: the capsules stay inside the skin all round and
        // reach it closely on the flat sides too (a round capsule there sticks out by the difference).
        [Fact]
        public void Flat_EllipticTube_HugsTheSkinAllRound()
        {
            var skin = Tube(0.3f, 0.2f, new Vector2(0.05f, -0.03f));
            Vector3 a = Vector3.zero, b = Vector3.right;
            Assert.True(CapsuleFit.Flat(a, b, skin, out var shift, out var spread, out float r));
            var (lo, hi) = Clearance(skin, a, b, shift, spread, r);
            Assert.True(lo > -0.005f, $"sticks out {lo}");
            Assert.True(hi < 0.05f, $"falls short {hi}");
        }

        // A round tube: no spread, the radius just inside the skin.
        [Fact]
        public void Flat_RoundTube_OneCapsule()
        {
            var skin = Tube(0.1f, 0.1f, Vector2.zero);
            Assert.True(CapsuleFit.Flat(Vector3.zero, Vector3.right, skin, out var shift, out var spread, out float r));
            Assert.True(spread.magnitude < 0.01f, $"spread {spread.magnitude}");
            Assert.True(shift.magnitude < 0.005f);
            Assert.InRange(r, 0.085f, 0.1f);
        }

        [Fact]
        public void Flat_TooFewPoints_NoFit()
        {
            Assert.False(CapsuleFit.Flat(Vector3.zero, Vector3.right, new List<Vector3> { Vector3.up }, out _, out _, out _));
        }
    }
}
