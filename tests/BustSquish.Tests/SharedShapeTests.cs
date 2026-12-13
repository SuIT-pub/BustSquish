using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class SharedShapeTests
    {
        // Two soft bodies overlapping by 2*inset: each gives way only to the other's surface moved in by the inset, so
        // their skins meet halfway. The solver pushes again and again: the result must not creep to the full surface.
        [Fact]
        public void Sphere_Inset_PushesToTheInsetSurface()
        {
            var s = new SharedShape(); s.Set(new SphereShape(Vector3.zero, 1f), 0.1f);
            var p = new Vector3(0.6f, 0f, 0f); // 40 mm inside
            Assert.True(s.Push(p, 0f, out var t));
            Assert.Equal(0.9f, t.x, 4);
        }

        [Fact]
        public void Push_Repeated_StaysAtTheInsetSurface()
        {
            var s = new SharedShape(); s.Set(new SphereShape(Vector3.zero, 1f), 0.1f);
            var p = new Vector3(0.6f, 0f, 0f);
            for (int i = 0; i < 20; i++) if (s.Push(p, 0f, out var t)) p = t;
            Assert.Equal(0.9f, p.x, 4);
        }

        [Fact]
        public void WithinTheInset_NoPush()
        {
            var s = new SharedShape(); s.Set(new SphereShape(Vector3.zero, 1f), 0.1f);
            Assert.False(s.Push(new Vector3(0.95f, 0f, 0f), 0f, out var t));
            Assert.Equal(0.95f, t.x, 4);
        }

        [Fact]
        public void PushAlong_StopsAtTheInsetSurface()
        {
            var s = new SharedShape(); s.Set(new CapsuleShape(new Vector3(0f, -1f, 0f), new Vector3(0f, 1f, 0f), 0.5f), 0.1f);
            Assert.Equal(0.4f, s.PushAlong(new Vector3(0.1f, 0f, 0f), Vector3.right, 0f).x, 4);
            Assert.Equal(0.45f, s.PushAlong(new Vector3(0.45f, 0f, 0f), Vector3.right, 0f).x, 4);
        }

        [Fact]
        public void Outside_NoPush_AndKeepsTags()
        {
            var inner = new SphereShape(Vector3.zero, 1f) { SourceId = 7, Part = 91, Fine = true };
            var s = new SharedShape(); s.Set(inner, 0.1f);
            Assert.False(s.Push(new Vector3(2f, 0f, 0f), 0f, out _));
            Assert.Equal(7, s.SourceId); Assert.Equal(91, s.Part); Assert.True(s.Fine);
            Assert.Equal(inner.Bounds.Min, s.Bounds.Min);
        }

        // The overlap of two fitted shapes: sum of radii minus the distance of their axes.
        [Fact]
        public void Overlap_SphereSphere_CapsuleSphere()
        {
            Assert.Equal(0.5f, ShapeOverlap.Of(new SphereShape(Vector3.zero, 1f), new SphereShape(new Vector3(1.5f, 0f, 0f), 1f)), 4);
            Assert.Equal(0.2f, ShapeOverlap.Of(new CapsuleShape(new Vector3(0f, -1f, 0f), new Vector3(0f, 1f, 0f), 0.5f), new SphereShape(new Vector3(0.8f, 0.5f, 0f), 0.5f)), 4);
            Assert.Equal(0f, ShapeOverlap.Of(new SphereShape(Vector3.zero, 1f), new SphereShape(new Vector3(3f, 0f, 0f), 1f)), 4);
        }
    }
}
