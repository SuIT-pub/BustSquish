using System.Collections.Generic;
using BustSquish.Presets;
using Xunit;

namespace BustSquish.Tests
{
    public class BreastShapeTests
    {
        [Fact]
        public void Standard_MatchesSettingsDefaults()
        {
            var s = BreastShape.Standard;
            Assert.True(s.On);
            Assert.Equal(0.5f, s.Softness, 5);
            Assert.Equal(0.5f, s.BulgeShare, 5);
            Assert.Equal(0f, s.SkinMm, 5);
            Assert.Equal(120f, s.MaxDepthMm, 5);
            Assert.Equal(4f, s.ChestDentMm, 5);
            Assert.Equal(0.8f, s.GiveWay, 5);
            Assert.Equal(0.5f, s.Grip, 5);
            Assert.Equal(30f, s.PressSpeed, 5);
            Assert.Equal(8f, s.ReleaseSpeed, 5);
        }

        [Fact]
        public void SameAs_IgnoresNoiseBelow0001()
        {
            var a = BreastShape.Standard;
            var b = a; b.Softness = 0.50004f;
            Assert.True(a.SameAs(b));
            b.Softness = 0.51f;
            Assert.False(a.SameAs(b));
            var c = a; c.On = false;
            Assert.False(a.SameAs(c));
            var d = a; d.MaxDepthMm = 120.004f;
            Assert.True(a.SameAs(d));
            d.MaxDepthMm = 119f;
            Assert.False(a.SameAs(d));
        }

        [Fact]
        public void WriteRead_RoundTrips()
        {
            var s = new BreastShape
            {
                On = false, Softness = 0.085f, BulgeShare = 0.3f, SkinMm = 0.72f, MaxDepthMm = 50f, ChestDentMm = 0f,
                GiveWay = 0.65f, Grip = 0.9f, PressSpeed = 12f, ReleaseSpeed = 3f,
            };
            var d = new Dictionary<string, object>();
            s.Write(d);
            Assert.True(BreastShape.TryRead(d, out var r));
            Assert.True(s.SameAs(r));
            Assert.False(r.On);
        }

        [Fact]
        public void TryRead_MissingKey_TakesStandard()
        {
            var d = new Dictionary<string, object> { ["softness"] = 0.1f };
            Assert.True(BreastShape.TryRead(d, out var r));
            Assert.Equal(0.1f, r.Softness, 5);
            var expect = BreastShape.Standard; expect.Softness = 0.1f;
            Assert.True(expect.SameAs(r));
        }

        [Fact]
        public void TryRead_NoKeys_False()
        {
            Assert.False(BreastShape.TryRead(new Dictionary<string, object> { ["other"] = 1f }, out _));
            Assert.False(BreastShape.TryRead(null, out _));
        }
    }
}
