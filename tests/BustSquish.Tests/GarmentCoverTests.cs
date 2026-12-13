using BustSquish.Clothing;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class GarmentCoverTests
    {
        // Flat skin: 11 × 11 points 0.1 apart at z = 0, normals +z. Fabric: one big triangle at height z over the middle.
        private static void Skin(out Vector3[] pos, out Vector3[] nrm)
        {
            pos = new Vector3[121]; nrm = new Vector3[121];
            for (int y = 0; y < 11; y++)
                for (int x = 0; x < 11; x++) { pos[y * 11 + x] = new Vector3(x * 0.1f, y * 0.1f, 0f); nrm[y * 11 + x] = Vector3.forward; }
        }

        private static Vector3[] Fabric(float z) => new[] { new Vector3(0.2f, 0.2f, z), new Vector3(0.9f, 0.3f, z), new Vector3(0.4f, 0.9f, z) };
        private static readonly int[] Tri = { 0, 1, 2 };
        private const int Mid = 5 * 11 + 5;

        [Fact]
        public void Build_FindsTheTriangleAboveTheSkin()
        {
            Skin(out var sp, out var sn);
            var c = GarmentCover.Build(Fabric(0.03f), Tri, sp, sn, 0.4f);
            Assert.True(c.Has(Mid));
            Assert.Equal(0.03f, c.Height(Mid), 4);
            Assert.False(c.Has(0)); // (0, 0): outside the triangle
        }

        [Fact]
        public void Lift_PushesFabricOutWhereSkinPokesThrough()
        {
            Skin(out var sp, out var sn);
            var fab = Fabric(0.03f);
            var c = GarmentCover.Build(fab, Tri, sp, sn, 0.4f);
            var now = (Vector3[])sp.Clone();
            now[Mid] += new Vector3(0f, 0f, 0.05f); // the skin comes out 5 mm above the fabric
            var delta = new Vector3[3];
            int lifted = c.Lift(fab, now, sn, 0.015f, delta, out float deepest);
            Assert.True(lifted >= 1);
            Assert.InRange(deepest, 0.034f, 0.036f); // skin 2 mm above fabric + 1.5 mm gap = 3.5 mm
            var moved = new Vector3[3];
            for (int k = 0; k < 3; k++) moved[k] = fab[k] + delta[k];
            float h = Height(moved, now[Mid]);
            Assert.True(h >= 0.015f - 1e-4f, $"fabric {h * 100f:F2} mm above the skin");
        }

        [Fact]
        public void Covers_IsTrueOnlyForSkinWithFabricCloseAboveIt()
        {
            Skin(out var sp, out var sn);
            var fab = new[] { new Vector3(0.2f, 0.2f, 0.03f), new Vector3(0.9f, 0.3f, 0.03f), new Vector3(0.4f, 0.9f, 0.03f) };
            var c = GarmentCover.Build(fab, new[] { 0, 1, 2 }, sp, sn, 0.4f);
            Assert.True(c.Covers(Mid, 0.05f));   // 3 mm above, within 5 mm
            Assert.False(c.Covers(Mid, 0.02f));  // farther than 2 mm
            Assert.False(c.Covers(0, 0.05f));    // a corner of the skin with no fabric above
        }

        [Fact]
        public void Refit_FindsTheTriangleASlidSkinPointLiesUnderNow()
        {
            // Two triangles side by side; the point was bound under the first. The pose changed: it lies under the second
            // now. Refit walks over to it, and a lift there moves the second triangle's corners.
            Skin(out var sp, out var sn);
            var fab = new[] { new Vector3(0.2f, 0.2f, 0.03f), new Vector3(0.9f, 0.3f, 0.03f), new Vector3(0.4f, 0.9f, 0.03f), new Vector3(1.1f, 1.0f, 0.03f) };
            var tris = new[] { 0, 1, 2, 1, 3, 2 };
            var c = GarmentCover.Build(fab, tris, sp, sn, 0.4f);
            Assert.Equal(0, c.Tri(Mid));
            var rest = (Vector3[])sp.Clone();
            rest[Mid] = new Vector3(0.85f, 0.75f, 0f);
            var restH = new float[sp.Length];
            Assert.Equal(1, c.Refit(fab, rest, sn, restH));
            Assert.Equal(3, c.Tri(Mid));
            Assert.Equal(0.03f, restH[Mid], 4);
            var now = (Vector3[])rest.Clone();
            now[Mid] += new Vector3(0f, 0f, 0.05f);
            var delta = new Vector3[4];
            Assert.True(c.Lift(fab, now, sn, 0.015f, delta, out _, restH) >= 1);
            Assert.True(delta[3].z > 0f, "the second triangle's own corner is lifted");
        }

        [Fact]
        public void Lift_LeavesASkinPointThatSlidOutFromUnderItsTriangle()
        {
            // Bound under the triangle; then the pose changed (or a cheek slid with its bone) and the point lies several
            // triangle widths to the side. It is not under that triangle any more: lifting it toward the point dragged the
            // fabric 12 mm into the other cheek.
            Skin(out var sp, out var sn);
            var fab = Fabric(0.03f);
            var c = GarmentCover.Build(fab, Tri, sp, sn, 0.4f);
            var now = (Vector3[])sp.Clone();
            now[Mid] += new Vector3(2.5f, 0f, 0.05f); // 25 cm to the side, and above the fabric's plane
            var delta = new Vector3[3];
            c.Lift(fab, now, sn, 0.015f, delta, out _);
            for (int k = 0; k < 3; k++) Assert.Equal(Vector3.zero, delta[k]);
        }

        [Fact]
        public void Lift_NeverPushesFabricIntoTheSkin_WhenItsTriangleTurnedOver()
        {
            // A cheek's bone moved under fabric bridging the crease: a triangle turned over since the build, its normal
            // (times the side found at the build) now points into the skin. Lifting along it pulled the fabric 19 mm in.
            Skin(out var sp, out var sn);
            var fab = Fabric(0.03f);
            var c = GarmentCover.Build(fab, Tri, sp, sn, 0.4f);
            var turned = new[] { fab[0], fab[2], fab[1] }; // same place, opposite winding: its normal now points -z
            var now = (Vector3[])sp.Clone();
            now[Mid] += new Vector3(0f, 0f, 0.05f);
            var delta = new Vector3[3];
            int lifted = c.Lift(turned, now, sn, 0.015f, delta, out _);
            Assert.True(lifted >= 1, $"lifted {lifted}");
            for (int k = 0; k < 3; k++) Assert.True(delta[k].z >= -1e-6f, $"corner {k} moved {delta[k].z * 100f:F2} mm into the skin");
            var moved = new Vector3[3];
            for (int k = 0; k < 3; k++) moved[k] = turned[k] + delta[k];
            float h = Height(new[] { moved[0], moved[2], moved[1] }, now[Mid]);
            // The corners were swapped, so the build's barycentric weights point at another spot of the same plane: the
            // fabric comes out over the skin, near the gap (not exactly at it).
            Assert.True(h >= 0.01f, $"fabric {h * 100f:F2} mm above the skin");
            Assert.True(delta[0].z + delta[1].z + delta[2].z > 0f);
        }

        [Fact]
        public void Lift_CatchesSkinComingThroughWhoseNormalRunsAlongTheFabric()
        {
            // The side of a nipple: its normal runs almost along the cup (cos 0.24), so it finds the fabric 12 cm off to
            // the side. The breast moves 5 mm forward against the cup: 2 mm of it come through the fabric. Measured along
            // that normal the fabric still lies 11 cm "above" it, and nothing was lifted (the nipple poked through).
            Skin(out var sp, out var sn);
            sn[Mid] = new Vector3(1f, 0f, 0.25f).normalized;
            var fab = Fabric(0.03f);
            var c = GarmentCover.Build(fab, Tri, sp, sn, 0.4f);
            Assert.True(c.Has(Mid));
            var now = (Vector3[])sp.Clone();
            now[Mid] += new Vector3(0f, 0f, 0.05f);
            var delta = new Vector3[3];
            Assert.True(c.Lift(fab, now, sn, 0.015f, delta, out _) >= 1);
            var moved = new Vector3[3];
            for (int k = 0; k < 3; k++) moved[k] = fab[k] + delta[k];
            // The fabric plane over the point, along the fabric's own normal: at least the gap in front of it.
            var tn = Vector3.Cross(moved[1] - moved[0], moved[2] - moved[0]).normalized;
            float h = Vector3.Dot(moved[0] - now[Mid], tn);
            Assert.True(h >= 0.015f - 1e-4f, $"fabric {h * 100f:F2} mm in front of the skin");
        }

        [Fact]
        public void Lift_LeavesFabricAboveAlone()
        {
            Skin(out var sp, out var sn);
            var fab = Fabric(0.03f);
            var c = GarmentCover.Build(fab, Tri, sp, sn, 0.4f);
            var delta = new Vector3[3];
            Assert.Equal(0, c.Lift(fab, sp, sn, 0.015f, delta, out _));
            Assert.All(delta, d => Assert.Equal(Vector3.zero, d));
        }

        [Fact]
        public void Lift_KeepsRestHeightWhenBelowGap()
        {
            Skin(out var sp, out var sn);
            var fab = Fabric(0.01f); // 1 mm above the skin at rest, gap 1.5 mm: keeps 1 mm
            var c = GarmentCover.Build(fab, Tri, sp, sn, 0.4f);
            var now = (Vector3[])sp.Clone();
            now[Mid] += new Vector3(0f, 0f, 0.02f);
            var delta = new Vector3[3];
            c.Lift(fab, now, sn, 0.015f, delta, out _);
            var moved = new Vector3[3];
            for (int k = 0; k < 3; k++) moved[k] = fab[k] + delta[k];
            Assert.InRange(Height(moved, now[Mid]), 0.01f - 1e-4f, 0.0125f);
        }

        [Fact]
        public void Lift_TakesTheRestHeightOfThePoseNow_NotOfTheBind()
        {
            // Bound in a pose where the fabric lay 1 mm above the skin; in the pose now the game draws it right on the skin.
            // Nothing presses: the fabric must stay where the game draws it (lifting it to the old 1 mm moved the bikini).
            Skin(out var sp, out var sn);
            var c = GarmentCover.Build(Fabric(0.01f), Tri, sp, sn, 0.4f);
            var restNow = Fabric(0f);
            var h = new float[sp.Length];
            c.RestHeights(restNow, sp, sn, h);
            Assert.Equal(0f, h[Mid], 4);
            var delta = new Vector3[3];
            Assert.Equal(0, c.Lift(restNow, sp, sn, 0.015f, delta, out _, h));
            Assert.All(delta, d => Assert.Equal(Vector3.zero, d));
        }

        [Fact]
        public void Lift_WithRestOfThePoseNow_StillKeepsThatHeightOverADent()
        {
            // Same rest heights as at the bind: lifts exactly like the plain overload (skin pushed out 2 mm under 1 mm fabric).
            Skin(out var sp, out var sn);
            var fab = Fabric(0.01f);
            var c = GarmentCover.Build(fab, Tri, sp, sn, 0.4f);
            var now = (Vector3[])sp.Clone();
            now[Mid] += new Vector3(0f, 0f, 0.02f);
            var d1 = new Vector3[3]; var d2 = new Vector3[3];
            int a = c.Lift(fab, now, sn, 0.015f, d1, out float da);
            var h = new float[sp.Length];
            c.RestHeights(fab, sp, sn, h);
            int b = c.Lift(fab, now, sn, 0.015f, d2, out float db, h);
            Assert.Equal(a, b);
            Assert.Equal(da, db, 6);
            for (int k = 0; k < 3; k++) Assert.Equal(0f, (d1[k] - d2[k]).magnitude, 6);
        }

        // Height of the plane through the triangle above (x, y) of p.
        private static float Height(Vector3[] t, Vector3 p)
        {
            var n = Vector3.Cross(t[1] - t[0], t[2] - t[0]).normalized;
            if (n.z < 0f) n = -n;
            float zOnPlane = t[0].z - (n.x * (p.x - t[0].x) + n.y * (p.y - t[0].y)) / n.z;
            return zOnPlane - p.z;
        }
    }
}
