using System.Collections.Generic;
using BustSquish.Core;
using BustSquish.Clothing;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class GarmentCollideTests
    {
        // A line of garment vertices along x, 0.02 (2 mm) apart, at height z above flat skin (z = 0, normals +z).
        private static void Line(int n, float z, out Vector3[] pos, out Vector3[] skin, out Vector3[] nrm, out bool[] bound, out GarmentCollide gc)
        {
            pos = new Vector3[n]; skin = new Vector3[n]; nrm = new Vector3[n]; bound = new bool[n];
            var a = new int[n - 1]; var b = new int[n - 1];
            for (int i = 0; i < n; i++)
            {
                float x = (i - n / 2) * 0.02f;
                pos[i] = new Vector3(x, 0f, z); skin[i] = new Vector3(x, 0f, 0f); nrm[i] = Vector3.forward; bound[i] = true;
                if (i > 0) { a[i - 1] = i - 1; b[i - 1] = i; }
            }
            gc = new GarmentCollide(n, a, b);
        }

        [Fact]
        public void InsideCapsule_PushedOut()
        {
            Line(1, 0.1f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape> { new CapsuleShape(new Vector3(-1f, 0f, 0.11f), new Vector3(1f, 0f, 0.11f), 0.03f) };
            var push = new Vector3[1];
            int hit = gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push);
            Assert.Equal(1, hit);
            Assert.Equal(0.08f, pos[0].z + push[0].z, 4);
        }

        [Fact]
        public void HandBetweenSkinAndFabric_FabricGoesUnderIt()
        {
            // Loose fabric 20 mm above the skin, a finger (12 mm thick) lying on the skin under it: the hand presses the fabric
            // down, it ends under the finger, not over it.
            Line(1, 0.2f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape> { new SphereShape(new Vector3(0f, 0f, 0.08f), 0.06f) };
            var push = new Vector3[1];
            int hit = gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push);
            Assert.Equal(1, hit);
            Assert.Equal(0.02f, pos[0].z + push[0].z, 3);
        }

        [Fact]
        public void PressUnder_AfterCollide_FindsTheHandsUnderside()
        {
            // Fabric lifted afterwards (over the skin bulging between the fingers) is held under the hand again.
            Line(1, 0.01f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape> { new SphereShape(new Vector3(0f, 0f, 0.08f), 0.06f) };
            gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, new Vector3[1]);
            var lifted = new Vector3(0f, 0f, 0.1f);
            Assert.True(gc.PressUnder(lifted, Vector3.forward, 0.1f, 0.01f, shapes, out float target));
            Assert.Equal(0.02f, target, 3);
        }

        [Fact]
        public void TightFabric_UnderAHandReachingTheSkin_StaysUnder()
        {
            // Fabric on the skin (at the gap) inside a finger that reaches down to the skin: not pushed over the finger.
            Line(1, 0.01f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape> { new SphereShape(new Vector3(0f, 0f, 0f), 0.04f) };
            var push = new Vector3[1];
            gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push);
            Assert.True(pos[0].z + push[0].z <= 0.0101f, $"ended at {(pos[0].z + push[0].z) * 100f:F1} mm");
        }

        [Fact]
        public void HandAboveFabric_LeavesIt()
        {
            Line(1, 0.1f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape> { new SphereShape(new Vector3(0f, 0f, 0.2f), 0.05f) };
            var push = new Vector3[1];
            Assert.Equal(0, gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push));
            Assert.Equal(Vector3.zero, push[0]);
        }

        [Fact]
        public void NeverBelowSkinPlusGap()
        {
            Line(1, 0.03f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape> { new CapsuleShape(new Vector3(-1f, 0f, 0.04f), new Vector3(1f, 0f, 0.04f), 0.05f) };
            var push = new Vector3[1];
            gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push);
            Assert.Equal(0.01f, pos[0].z + push[0].z, 4);
        }

        [Fact]
        public void Neighbours_CarriedSmoothly()
        {
            Line(21, 0.1f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape> { new SphereShape(new Vector3(0f, 0f, 0.12f), 0.03f) };
            var push = new Vector3[21];
            gc.Collide(pos, skin, nrm, bound, 0f, shapes, 0.15f, push);
            const int mid = 10;
            Assert.True(push[mid].z < -0.005f, $"middle pushed {push[mid].z * 100f:F1} mm");
            for (int i = mid; i < 20; i++) Assert.True(-push[i + 1].z <= -push[i].z + 1e-6f, $"vertex {i + 1} pushed more than {i}");
            Assert.True(push[mid + 4].z < 0f, "a neighbour 8 mm away is carried along");
            Assert.Equal(0f, push[mid + 9].z);   // 18 mm: beyond the pushed ones (2 mm) + 15 mm
            Assert.Equal(0f, push[mid - 10].z);
        }

        [Fact]
        public void Unbound_Untouched()
        {
            Line(1, 0.1f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            bound[0] = false;
            var shapes = new List<Shape> { new CapsuleShape(new Vector3(-1f, 0f, 0.11f), new Vector3(1f, 0f, 0.11f), 0.03f) };
            var push = new Vector3[] { Vector3.one };
            Assert.Equal(0, gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push));
            Assert.Equal(Vector3.zero, push[0]);
        }

        private sealed class Counting : Shape
        {
            private readonly Shape _in; public int Calls;
            public Counting(Shape inner) { _in = inner; }
            public override Box3 Bounds => _in.Bounds;
            public override bool Push(Vector3 p, float skin, out Vector3 target) { Calls++; return _in.Push(p, skin, out target); }
        }

        [Fact]
        public void LooseFabric_HandFarUp_SamplesOnlyNearTheHand()
        {
            // Fabric 100 mm above the skin, a finger (r 3 mm) at 50 mm: the column is searched where the finger can be, not
            // in 3 mm steps all the way up from the skin.
            Line(1, 1f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var finger = new Counting(new SphereShape(new Vector3(0f, 0f, 0.5f), 0.03f));
            var push = new Vector3[1];
            Assert.Equal(1, gc.Collide(pos, skin, nrm, bound, 0.01f, new List<Shape> { finger }, 0.15f, push));
            Assert.Equal(0.47f, pos[0].z + push[0].z, 2);
            Assert.True(finger.Calls <= 20, $"{finger.Calls} samples");
        }

        [Fact]
        public void ManyPushed_CarriedInOnePass()
        {
            // 1000 vertices 2 mm apart, all pushed by one long finger: carrying the pushes visits each vertex about once,
            // not once per pushed vertex within reach.
            int n = 1000;
            var pos = new Vector3[n]; var skin = new Vector3[n]; var nrm = new Vector3[n]; var bound = new bool[n];
            var a = new int[n - 1]; var b = new int[n - 1];
            for (int i = 0; i < n; i++)
            {
                float x = (i - n / 2) * 0.002f;
                pos[i] = new Vector3(x, 0f, 0.1f); skin[i] = new Vector3(x, 0f, 0f); nrm[i] = Vector3.forward; bound[i] = true;
                if (i > 0) { a[i - 1] = i - 1; b[i - 1] = i; }
            }
            var gc = new GarmentCollide(n, a, b);
            var shapes = new List<Shape> { new CapsuleShape(new Vector3(-0.5f, 0f, 0.11f), new Vector3(0.5f, 0f, 0.11f), 0.03f) };
            var push = new Vector3[n];
            gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push);
            Assert.True(gc.LastVisits <= 3 * n, $"{gc.LastVisits} visits");
            Assert.Equal(0.08f, pos[n / 2].z + push[n / 2].z, 4);
        }

        [Fact]
        public void ManyShapesElsewhere_NotLookedAt()
        {
            // 200 small colliders spread a metre away (the other arm, another character) and one finger on the fabric: each
            // vertex looks only at the shapes near it, not at every shape's box.
            int n = 100;
            Line(n, 0.1f, out var pos, out var skin, out var nrm, out var bound, out var gc);
            var shapes = new List<Shape>();
            for (int k = 0; k < 200; k++) shapes.Add(new SphereShape(new Vector3(10f + 0.3f * (k % 10), 0.3f * (k / 10), 0f), 0.05f));
            shapes.Add(new CapsuleShape(new Vector3(-1f, 0f, 0.11f), new Vector3(1f, 0f, 0.11f), 0.03f));
            var push = new Vector3[n];
            Assert.Equal(n, gc.Collide(pos, skin, nrm, bound, 0.01f, shapes, 0.15f, push));
            Assert.Equal(0.08f, pos[0].z + push[0].z, 4);
            Assert.True(gc.LastBoxChecks <= 10 * n, $"{gc.LastBoxChecks} box checks");
        }
    }
}
