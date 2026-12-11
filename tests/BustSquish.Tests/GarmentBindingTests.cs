using BustSquish.Clothing;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class GarmentBindingTests
    {
        // Flat skin: 11 × 11 points 0.1 apart (10 mm) at z = 0, normals +z.
        private static void Skin(out Vector3[] pos, out Vector3[] nrm)
        {
            pos = new Vector3[121]; nrm = new Vector3[121];
            for (int y = 0; y < 11; y++)
                for (int x = 0; x < 11; x++) { pos[y * 11 + x] = new Vector3(x * 0.1f, y * 0.1f, 0f); nrm[y * 11 + x] = Vector3.forward; }
        }

        private static Vector3[] All(Vector3 v) { var a = new Vector3[121]; for (int i = 0; i < a.Length; i++) a[i] = v; return a; }

        [Fact]
        public void OnTheSkin_FollowsFully()
        {
            Skin(out var sp, out var sn);
            var b = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.02f) }, sp, sn, 0.4f);
            var off = new Vector3[1];
            b.Follow(All(new Vector3(0f, 0f, -0.1f)), off);
            Assert.Equal(-0.1f, off[0].z, 4);
            Assert.Equal(0.02f, b.Height(0), 4);
        }

        [Fact]
        public void HighAbove_FollowsFaded()
        {
            Skin(out var sp, out var sn);
            var b = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.2f) }, sp, sn, 0.4f);
            var off = new Vector3[1];
            b.Follow(All(new Vector3(0f, 0f, -0.1f)), off);
            float f = GarmentBinding.Fade(0.2f);
            Assert.InRange(f, 0.01f, 0.99f);
            Assert.Equal(-0.1f * f, off[0].z, 3);
        }

        [Fact]
        public void BeyondReach_Unbound()
        {
            Skin(out var sp, out var sn);
            var b = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.5f) }, sp, sn, 0.4f);
            var off = new Vector3[] { Vector3.one };
            b.Follow(All(new Vector3(0f, 0f, -0.1f)), off);
            Assert.False(b.IsBound(0));
            Assert.Equal(Vector3.zero, off[0]);
        }

        [Fact]
        public void Weights_BetweenTwoSkinPoints()
        {
            Skin(out var sp, out var sn);
            var b = GarmentBinding.Bind(new[] { new Vector3(0.55f, 0.5f, 0.01f) }, sp, sn, 0.4f);
            var skinOff = new Vector3[121];
            skinOff[5 * 11 + 5] = new Vector3(0f, 0f, -0.1f); // only the point at (0.5, 0.5)
            var off = new Vector3[1];
            b.Follow(skinOff, off);
            Assert.InRange(off[0].z, -0.099f, -0.001f);
        }

        [Fact]
        public void Covered_MarksSkinUnderTightFabric()
        {
            Skin(out var sp, out var sn);
            var tight = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.02f) }, sp, sn, 0.4f);
            var cov = new bool[121];
            tight.Covered(cov);
            Assert.True(cov[5 * 11 + 5]);
            var loose = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.2f) }, sp, sn, 0.4f);
            cov = new bool[121];
            loose.Covered(cov);
            Assert.DoesNotContain(true, cov);
        }

        [Fact]
        public void Least_IsRestHeightCappedByGap()
        {
            Skin(out var sp, out var sn);
            var b = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.02f), new Vector3(0.5f, 0.5f, 0.01f), new Vector3(0.5f, 0.5f, -0.02f) }, sp, sn, 0.4f);
            Assert.Equal(0.015f, b.Least(0, 0.015f), 4);
            Assert.Equal(0.01f, b.Least(1, 0.015f), 4);
            Assert.Equal(-0.02f, b.Least(2, 0.015f), 4); // inside the skin at rest (a sloppy mod): not made worse, not fixed
        }

        [Fact]
        public void LeastNow_TakesTheRestHeightOfThePoseNow()
        {
            // Bound 1 mm above the skin; in the pose now the game draws it on the skin (0) or 0.5 mm higher than the skin
            // moved: the floor is that height now (capped by the gap), not the height at the bind.
            Skin(out var sp, out var sn);
            var b = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.01f) }, sp, sn, 0.4f);
            Assert.Equal(0f, b.LeastNow(0, new Vector3(0.5f, 0.5f, 0f), sp, sn, 0.015f), 4);
            Assert.Equal(0.015f, b.LeastNow(0, new Vector3(0.5f, 0.5f, 0.03f), sp, sn, 0.015f), 4);
            var shifted = new Vector3[sp.Length];
            for (int i = 0; i < sp.Length; i++) shifted[i] = sp[i] + new Vector3(0f, 0f, -0.005f);
            Assert.Equal(0.005f, b.LeastNow(0, new Vector3(0.5f, 0.5f, 0f), shifted, sn, 0.015f), 4);
        }

        [Fact]
        public void KeepAbove_LiftsFabricBelowTheSkin()
        {
            var p = GarmentBinding.KeepAbove(new Vector3(0.3f, 0.2f, -0.05f), Vector3.zero, Vector3.forward, 0.015f, out float below);
            Assert.Equal(0.015f, p.z, 5);
            Assert.Equal(0.3f, p.x, 5);
            Assert.Equal(0.065f, below, 5);
        }

        [Fact]
        public void KeepAbove_LeavesFabricAboveAlone()
        {
            var q = new Vector3(0.3f, 0.2f, 0.05f);
            Assert.Equal(q, GarmentBinding.KeepAbove(q, Vector3.zero, Vector3.forward, 0.015f, out float below));
            Assert.Equal(0f, below);
        }

        [Fact]
        public void SkinUnder_IsTheDentedSkinPoint()
        {
            Skin(out var sp, out var sn);
            var b = GarmentBinding.Bind(new[] { new Vector3(0.5f, 0.5f, 0.02f) }, sp, sn, 0.4f);
            var dented = new Vector3[121];
            for (int i = 0; i < 121; i++) dented[i] = sp[i] + new Vector3(0f, 0f, -0.1f);
            b.SkinUnder(0, dented, sn, out var point, out var normal);
            Assert.Equal(-0.1f, point.z, 4);
            Assert.Equal(1f, normal.z, 4);
        }
    }
}
