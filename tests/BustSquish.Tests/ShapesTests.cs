using System;
using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class ShapesTests
    {
        // Sphere and capsule find where a ray leaves them exactly (it runs for every held skin point every frame); the
        // result is the bisection's, also for rays along and across the capsule's axis and through its end caps.
        [Fact]
        public void PushAlong_SphereAndCapsule_MatchBisection()
        {
            var rnd = new System.Random(7);
            float R() => (float)rnd.NextDouble() * 2f - 1f;
            var shapes = new Shape[]
            {
                new SphereShape(new Vector3(0.1f, -0.2f, 0.3f), 0.2f),
                new CapsuleShape(new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0.1f, 0f), 0.15f),
                new CapsuleShape(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 0f), 0.1f), // degenerate: a sphere
            };
            var dirs = new[] { Vector3.right, Vector3.up, new Vector3(1f, 0.1f, 0f).normalized };
            int tested = 0;
            foreach (var s in shapes)
                for (int i = 0; i < 400; i++)
                {
                    var b = s.Bounds;
                    var p = new Vector3(Mathf.Lerp(b.Min.x, b.Max.x, (R() + 1f) / 2f), Mathf.Lerp(b.Min.y, b.Max.y, (R() + 1f) / 2f), Mathf.Lerp(b.Min.z, b.Max.z, (R() + 1f) / 2f));
                    if (!s.Push(p, 0.002f, out _)) continue;
                    var d = i < dirs.Length ? dirs[i] : new Vector3(R(), R(), R()).normalized;
                    if (d == Vector3.zero) continue;
                    var exact = s.PushAlong(p, d, 0.002f);
                    var bisect = s.PushAlongByBisection(p, d, 0.002f);
                    Assert.True((exact - bisect).magnitude < 1e-4f, $"{s.GetType().Name} p {p.ToString("F4")} d {d.ToString("F3")}: {exact.ToString("F5")} vs {bisect.ToString("F5")}");
                    tested++;
                }
            Assert.True(tested > 300, tested.ToString());
        }

        [Fact]
        public void Sphere_PointInside_PushedToSurfacePlusSkin()
        {
            var s = new SphereShape(Vector3.zero, 0.05f);
            Assert.True(s.Push(new Vector3(0, 0, 0.03f), 0.002f, out var t));
            Mat3Tests.Near(new Vector3(0, 0, 0.052f), t);
        }

        [Fact]
        public void Sphere_PointFarOutside_NoPush()
        {
            var s = new SphereShape(Vector3.zero, 0.05f);
            Assert.False(s.Push(new Vector3(0, 0, 0.2f), 0.002f, out _));
        }

        [Fact]
        public void Sphere_PointWithinSkin_Pushed()
        {
            var s = new SphereShape(Vector3.zero, 0.05f);
            Assert.True(s.Push(new Vector3(0, 0.051f, 0), 0.002f, out var t));
            Mat3Tests.Near(new Vector3(0, 0.052f, 0), t);
        }

        [Fact]
        public void Capsule_PointBesideSegmentMiddle_PushedRadially()
        {
            var c = new CapsuleShape(new Vector3(0, -1, 0), new Vector3(0, 1, 0), 0.1f);
            Assert.True(c.Push(new Vector3(0.05f, 0.3f, 0), 0f, out var t));
            Mat3Tests.Near(new Vector3(0.1f, 0.3f, 0), t);
        }

        [Fact]
        public void Capsule_DegenerateSegment_ActsAsSphere()
        {
            var c = new CapsuleShape(new Vector3(1, 1, 1), new Vector3(1, 1, 1), 0.1f);
            Assert.True(c.Push(new Vector3(1, 1, 1.05f), 0f, out var t));
            Mat3Tests.Near(new Vector3(1, 1, 1.1f), t);
        }

        [Fact]
        public void Box_PointInside_PushedThroughNearestFace()
        {
            float h = (float)Math.Sqrt(0.5);
            // Rotated 45° about Y: local X = (h, 0, -h), local Z = (h, 0, h).
            var b = new BoxShape(Vector3.zero, new Vector3(h, 0, -h), Vector3.up, new Vector3(h, 0, h), new Vector3(1f, 1f, 0.2f));
            // 0.15 along local Z: nearest face is +Z at 0.2.
            var p = new Vector3(h, 0, h) * 0.15f;
            Assert.True(b.Push(p, 0f, out var t));
            Mat3Tests.Near(new Vector3(h, 0, h) * 0.2f, t);
        }

        [Fact]
        public void Box_PointOutsideNearCorner_NoPushBeyondSkin()
        {
            var b = new BoxShape(Vector3.zero, Vector3.right, Vector3.up, Vector3.forward, new Vector3(1, 1, 1));
            Assert.False(b.Push(new Vector3(1.1f, 1.1f, 0), 0.01f, out _));
            Assert.True(b.Push(new Vector3(1.005f, 0.5f, 0), 0.01f, out var t));
            Mat3Tests.Near(new Vector3(1.01f, 0.5f, 0), t);
        }

        [Fact]
        public void Box3_Overlaps()
        {
            var a = new Box3(new Vector3(0, 0, 0), new Vector3(1, 1, 1));
            Assert.True(a.Overlaps(new Box3(new Vector3(0.5f, 0.5f, 0.5f), new Vector3(2, 2, 2))));
            Assert.False(a.Overlaps(new Box3(new Vector3(1.1f, 0, 0), new Vector3(2, 1, 1))));
            Assert.True(a.Expanded(0.2f).Overlaps(new Box3(new Vector3(1.1f, 0, 0), new Vector3(2, 1, 1))));
        }

        [Fact]
        public void Box3_Encapsulate_FromEmpty()
        {
            var a = Box3.Empty;
            a.Encapsulate(new Vector3(1, 2, 3));
            a.Encapsulate(new Vector3(-1, 0, 5));
            Assert.Equal(new Vector3(-1, 0, 3), a.Min);
            Assert.Equal(new Vector3(1, 2, 5), a.Max);
        }
    }

    public class ColliderFilterTests
    {
        [Fact]
        public void Filter_HandCollider_Counts() =>
            Assert.True(ColliderFilter.CountsOnOwnCharacter(new[] { "cf_hit_Hand_L", "cf_J_Hand_L", "cf_J_ArmLow01_L", "cf_J_ArmUp00_L", "cf_J_Shoulder_L", "cf_J_Spine03" }));

        [Fact]
        public void Filter_MuneCollider_Excluded() =>
            Assert.False(ColliderFilter.CountsOnOwnCharacter(new[] { "cf_hit_Mune02_s_L", "cf_J_Mune02_L", "cf_J_Mune00_L", "cf_J_Spine03" }));

        [Fact]
        public void Filter_SpineCollider_Excluded() =>
            Assert.False(ColliderFilter.CountsOnOwnCharacter(new[] { "cf_hit_Spine02", "cf_J_Spine02_s", "cf_J_Spine02", "cf_J_Spine01", "cf_J_Hips" }));

        [Fact]
        public void Filter_KneeCollider_Counts() =>
            Assert.True(ColliderFilter.CountsOnOwnCharacter(new[] { "cf_hit_Knee_L", "cf_J_LegKnee_dam_L", "cf_J_LegLow01_L", "cf_J_LegUp00_L", "cf_J_Kosi01", "cf_J_Hips" }));

        [Fact]
        public void Filter_OwnArmCollider() =>
            Assert.True(ColliderFilter.IsOwnArmOrHand(new[] { "HS2_Colliders_cf_J_ArmUp02_s_L", "cf_J_ArmUp02_s_L", "cf_J_ArmUp00_L", "cf_J_Shoulder_L", "cf_J_Spine03" }));

        [Fact]
        public void Filter_OwnKnee_NotArm() =>
            Assert.False(ColliderFilter.IsOwnArmOrHand(new[] { "cf_hit_Knee_L", "cf_J_LegKnee_dam_L", "cf_J_LegLow01_L", "cf_J_LegUp00_L", "cf_J_Kosi01", "cf_J_Hips" }));

        [Fact]
        public void Filter_OwnFingerCollider_IsHand() =>
            Assert.True(ColliderFilter.IsOwnArmOrHand(new[] { "cf_hit_Index02_L", "cf_J_Hand_Index02_L", "cf_J_Hand_Index01_L", "cf_J_Hand_L" }));

        [Fact]
        public void Filter_NoKnownBone_Excluded() =>
            Assert.False(ColliderFilter.CountsOnOwnCharacter(new[] { "something", "else" }));

        [Fact]
        public void Grown_KeepsSkinFartherAway()
        {
            // A hand's gap: the sphere acts 10 mm larger, for the skin and for the fabric.
            var g = new GrownShape(); g.Set(new SphereShape(Vector3.zero, 0.05f), 0.01f);
            Assert.True(g.Push(new Vector3(0.055f, 0f, 0f), 0f, out var t));
            Assert.Equal(0.06f, t.x, 4);
            Assert.False(g.Push(new Vector3(0.065f, 0f, 0f), 0f, out _));
            Assert.Equal(0.06f, g.Bounds.Max.x, 4);
            Assert.Equal(0.06f, g.Thickness, 4);
            Assert.Equal(0.07f, g.PushAlong(new Vector3(0.01f, 0f, 0f), Vector3.right, 0.01f).x, 3);
        }
    }
}
