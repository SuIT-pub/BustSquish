using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class SharedShapeTests
    {
        // Two soft bodies overlapping: each gives way by half, so their skins meet.
        [Fact]
        public void Sphere_HalfShare_PushesHalfAsFar()
        {
            var s = new SharedShape(); s.Set(new SphereShape(Vector3.zero, 1f), 0.5f);
            var p = new Vector3(0.8f, 0f, 0f); // 20 mm inside
            Assert.True(s.Push(p, 0f, out var t));
            Assert.Equal(0.9f, t.x, 4);
        }

        [Fact]
        public void PushAlong_HalfShare_HalfTheWay()
        {
            var s = new SharedShape(); s.Set(new CapsuleShape(new Vector3(0f, -1f, 0f), new Vector3(0f, 1f, 0f), 0.5f), 0.5f);
            var p = new Vector3(0.3f, 0f, 0f);
            var e = s.PushAlong(p, Vector3.right, 0f);
            Assert.Equal(0.4f, e.x, 4);
        }

        [Fact]
        public void Outside_NoPush_AndKeepsTags()
        {
            var inner = new SphereShape(Vector3.zero, 1f) { SourceId = 7, Part = 91, Fine = true };
            var s = new SharedShape(); s.Set(inner, 0.5f);
            Assert.False(s.Push(new Vector3(2f, 0f, 0f), 0f, out _));
            Assert.Equal(7, s.SourceId); Assert.Equal(91, s.Part); Assert.True(s.Fine);
            Assert.Equal(inner.Bounds.Min, s.Bounds.Min);
        }
    }
}
