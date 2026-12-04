using System;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class Mat3Tests
    {
        internal static void Near(Vector3 expected, Vector3 actual, float tol = 1e-5f)
        {
            Assert.True((expected - actual).magnitude <= tol, $"expected {expected.x:F6},{expected.y:F6},{expected.z:F6} got {actual.x:F6},{actual.y:F6},{actual.z:F6}");
        }

        [Fact]
        public void Vector3_MathWorksInTestHost()
        {
            Assert.Equal(Vector3.forward, Vector3.Cross(Vector3.right, Vector3.up));
            Assert.Equal(5f, new Vector3(3, 4, 0).magnitude, 5);
        }

        private static Mat3 RotZ30Scale()
        {
            float c = (float)Math.Cos(Math.PI / 6), s = (float)Math.Sin(Math.PI / 6);
            // rotation about Z times scale (1, 2, 0.5): columns scaled
            return new Mat3(
                c * 1f, -s * 2f, 0f,
                s * 1f, c * 2f, 0f,
                0f, 0f, 0.5f);
        }

        [Fact]
        public void Inverse_OfRotationTimesScale_RoundTrips()
        {
            var l = RotZ30Scale();
            Assert.True(l.TryInverse(out var inv));
            var v = new Vector3(0.3f, -1.2f, 2.5f);
            Near(v, inv.Mul(l.Mul(v)));
        }

        [Fact]
        public void Inverse_OfSingular_ReturnsFalse()
        {
            var l = new Mat3(1, 2, 3, 2, 4, 6, 0, 0, 1);
            Assert.False(l.TryInverse(out _));
        }

        [Fact]
        public void AddScaled_BlendsTwoAffines()
        {
            var plus = Affine3.FromRows(new Vector4(1, 0, 0, 1), new Vector4(0, 1, 0, 0), new Vector4(0, 0, 1, 0));
            var minus = Affine3.FromRows(new Vector4(1, 0, 0, -1), new Vector4(0, 1, 0, 0), new Vector4(0, 0, 1, 0));
            var blend = Affine3.Zero;
            blend.AddScaled(plus, 0.5f);
            blend.AddScaled(minus, 0.5f);
            Near(new Vector3(1, 2, 3), blend.Apply(new Vector3(1, 2, 3)));
        }
    }
}
