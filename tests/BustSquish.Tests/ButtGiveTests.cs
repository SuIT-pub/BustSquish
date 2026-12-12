using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class ButtGiveTests
    {
        [Fact]
        public void Target_NoGiveWay_Zero() => Assert.Equal(Vector3.zero, ButtGive.Target(new Vector3(0, 0, 0.1f), 0.2f, 0f, 1f));

        [Fact]
        public void Target_ScalesByGiveWayOverFollow()
        {
            var t = ButtGive.Target(new Vector3(0, 0, 0.1f), 0.2f, 0.3f, 10f);
            Assert.Equal(0.1f * 0.3f / 0.2f, t.z, 5);
        }

        [Fact]
        public void Target_ClampedToMaxMove()
        {
            var t = ButtGive.Target(new Vector3(0, 0, 1f), 0.1f, 1f, 0.4f);
            Assert.Equal(0.4f, t.magnitude, 5);
        }

        [Fact]
        public void Target_SkinBarelyOnTheBone_Zero() => Assert.Equal(Vector3.zero, ButtGive.Target(new Vector3(0, 0, 0.1f), 0.01f, 0.5f, 1f));

        [Fact]
        public void ContactFollow_WeightedByPush()
        {
            var push = new[] { new Vector3(0, 0, 0.1f), new Vector3(0, 0, 0.1f), Vector3.zero };
            var area = new[] { 1f, 1f, 1f };
            var side = new byte[] { 0, 0, 0 };
            var follow = new[] { 0.1f, 0.3f, 0.9f };
            ButtGive.ContactFollow(push, area, side, follow, out float l, out float r);
            Assert.Equal(0.2f, l, 5);
            Assert.Equal(0f, r, 5);
        }

        [Fact]
        public void Ease_MovesTowardsTarget_NotPast()
        {
            var t = new Vector3(0, 0, 1f);
            var a = ButtGive.Ease(Vector3.zero, t, 0.1f, 10f);
            Assert.InRange(a.z, 0.5f, 0.7f);
            Assert.True(ButtGive.Ease(a, t, 10f, 10f).z <= 1f);
        }

        [Fact]
        public void Deepest_MaxDepthAlongMeanDirection()
        {
            var push = new[] { new Vector3(0, 0, 0.2f), new Vector3(0, 0, 0.02f), new Vector3(0.05f, 0, 0), Vector3.zero };
            var side = new byte[] { 1, 1, 0, 0 };
            ButtGive.Deepest(push, side, out var l, out var r);
            Assert.Equal(0.2f, r.magnitude, 5);
            Assert.Equal(1f, r.normalized.z, 5);
            Assert.Equal(0.05f, l.x, 5);
        }

        [Fact]
        public void Unmoved_AddsWhatTheMoveTookAway()
        {
            var d = ButtGive.Unmoved(new Vector3(0, 0, 0.02f), new Vector3(0, 0, 0.1f), 0.3f);
            Assert.Equal(0.05f, d.z, 5);
        }

        [Fact]
        public void Unmoved_NoPressLeft_NoDepth() => Assert.Equal(Vector3.zero, ButtGive.Unmoved(Vector3.zero, new Vector3(0, 0, 0.1f), 0.3f));

        [Fact]
        public void Hold_KeepsTargetWithinDeadBand()
        {
            var t = new Vector3(0, 0, 0.1f);
            Assert.Equal(t, ButtGive.Hold(t, new Vector3(0, 0, 0.103f), 0.005f));
            Assert.Equal(0.11f, ButtGive.Hold(t, new Vector3(0, 0, 0.11f), 0.005f).z, 5);
        }
    }
}
