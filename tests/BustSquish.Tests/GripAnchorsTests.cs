using System.Linq;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class GripAnchorsTests
    {
        private static readonly Vector3 PushZ = new Vector3(0, 0, 1);

        private static void Near(Vector3 expected, Vector3 actual) =>
            Assert.True((expected - actual).magnitude < 1e-5f, $"expected {expected:F5}, got {actual:F5}");

        [Fact]
        public void Stick_BelowLimit_ForceIsDragTimesStiffness()
        {
            var g = new GripAnchors();
            g.Begin(7, Vector3.zero, Vector3.zero);
            var f = g.Force(7, new Vector3(0, 0.01f, 0), Vector3.zero, PushZ, 1f, 0.5f, 10f, 100f, out var slip, out bool slipping);
            Near(new Vector3(0, 0.1f, 0), f);
            Near(Vector3.zero, slip);
            Assert.False(slipping);
        }

        [Fact]
        public void PushDirectionComponent_Ignored()
        {
            var g = new GripAnchors();
            g.Begin(1, Vector3.zero, Vector3.zero);
            var f = g.Force(1, new Vector3(0, 0.01f, 0.02f), Vector3.zero, PushZ, 1f, 0.5f, 10f, 100f, out _, out _);
            Near(new Vector3(0, 0.1f, 0), f);
        }

        [Fact]
        public void OverLimit_Slips_ToLimit()
        {
            var g = new GripAnchors();
            g.Begin(1, Vector3.zero, Vector3.zero);
            var source = new Vector3(0, 0.2f, 0);
            var f = g.Force(1, source, Vector3.zero, PushZ, 1f, 0.5f, 10f, 100f, out var slip, out bool slipping);
            Assert.Equal(0.5f, f.magnitude, 5);
            Assert.Equal(0.05f, (source - slip).magnitude, 5);
            Assert.True(slipping);
        }

        [Fact]
        public void Cap_LimitsForce_AndSlips()
        {
            var g = new GripAnchors();
            g.Begin(1, Vector3.zero, Vector3.zero);
            var source = new Vector3(0, 0.2f, 0);
            var f = g.Force(1, source, Vector3.zero, PushZ, 1f, 0.5f, 10f, 0.1f, out var slip, out bool slipping);
            Assert.Equal(0.1f, f.magnitude, 5);
            Assert.Equal(0.01f, (source - slip).magnitude, 5);
            Assert.True(slipping);
        }

        [Fact]
        public void ZeroGrip_NoForce()
        {
            var g = new GripAnchors();
            g.Begin(1, Vector3.zero, Vector3.zero);
            var f = g.Force(1, new Vector3(0, 0.01f, 0), Vector3.zero, PushZ, 1f, 0f, 10f, 100f, out _, out _);
            Near(Vector3.zero, f);
        }

        [Fact]
        public void End_DropsAnchor()
        {
            var g = new GripAnchors();
            g.Begin(3, Vector3.zero, Vector3.one);
            Assert.True(g.Has(3));
            Assert.Equal(new[] { 3 }, g.Sources.ToArray());
            Assert.Equal(Vector3.one, g.BreastLocal(3));
            g.End(3);
            Assert.False(g.Has(3));
        }
    }
}
