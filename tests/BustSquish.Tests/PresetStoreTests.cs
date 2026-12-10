using System.Globalization;
using System.Linq;
using System.Threading;
using BustSquish.Presets;
using Xunit;

namespace BustSquish.Tests
{
    public class PresetStoreTests
    {
        [Fact]
        public void Shipped_Present()
        {
            var s = new PresetStore();
            Assert.Equal(new[] { "Standard", "Defined", "Soft", "Off" }, s.BreastNames.ToArray());
            Assert.Equal(new[] { "Bikini", "Bra", "Push-up", "Top/shirt", "Thick top/jacket" }, s.GarmentNames.ToArray());
            Assert.True(s.TryBreast("Defined", out var d));
            Assert.Equal(0.085f, d.Softness, 5);
            Assert.Equal(0.65f, d.GiveWay, 5);
            Assert.Equal(0.72f, d.SkinMm, 5);
            Assert.Equal(0f, d.ChestDentMm, 5);
            Assert.Equal(0.5f, d.Grip, 5);
            Assert.True(s.TryBreast("Off", out var off));
            Assert.False(off.On);
            Assert.True(s.TryGarment("Push-up", out var pu));
            Assert.Equal(0.6f, pu.Stiffness, 5);
            Assert.Equal(1.5f, pu.GapMm, 5);
            Assert.Equal(0.7f, pu.Hold, 5);
            Assert.True(s.IsShipped("Bikini", garment: true));
            Assert.False(s.IsShipped("Bikini", garment: false));
        }

        [Fact]
        public void SetBreast_ShippedName_Refused()
        {
            var s = new PresetStore();
            var x = BreastShape.Standard; x.Softness = 0.9f;
            Assert.False(s.SetBreast("Standard", x));
            Assert.True(s.TryBreast("Standard", out var st));
            Assert.Equal(0.5f, st.Softness, 5);
        }

        [Fact]
        public void SaveLoad_RoundTrips_UserOnly()
        {
            var old = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                var s = new PresetStore();
                var b = BreastShape.Standard; b.Softness = 0.25f; b.On = false;
                Assert.True(s.SetBreast("Mine", b));
                Assert.True(s.SetGarment("Lace bra", new GarmentValues { Stiffness = 0.4f, GapMm = 2.5f, Hold = 0.1f }));
                string text = s.Save();
                Assert.DoesNotContain("Standard", text);
                Assert.DoesNotContain("Bikini", text);
                Assert.DoesNotContain("0,25", text);
                var r = PresetStore.Load(text);
                Assert.True(r.TryBreast("Mine", out var rb));
                Assert.True(b.SameAs(rb));
                Assert.True(r.TryGarment("Lace bra", out var rg));
                Assert.True(new GarmentValues { Stiffness = 0.4f, GapMm = 2.5f, Hold = 0.1f }.SameAs(rg));
            }
            finally { Thread.CurrentThread.CurrentCulture = old; }
        }

        [Fact]
        public void Load_IgnoresUnknownKeysAndBadLines()
        {
            var r = PresetStore.Load("# comment\nbreast\tA\tsoftness=0.3\tfoo=1\nnonsense\ngarment\nweird\tB\tsoftness=1\nbreast\t\tsoftness=0.2\ngarment\tG\tstiffness=x\tgapMm=3\n");
            Assert.True(r.TryBreast("A", out var a));
            Assert.Equal(0.3f, a.Softness, 5);
            Assert.Equal(0.8f, a.GiveWay, 5);
            Assert.False(r.TryBreast("B", out _));
            Assert.True(r.TryGarment("G", out var g));
            Assert.Equal(0.6f, g.Stiffness, 5); // bad number: the Bra value
            Assert.Equal(3f, g.GapMm, 5);
            Assert.Equal(new[] { "Standard", "Defined", "Soft", "Off", "A" }, r.BreastNames.ToArray());
        }

        [Fact]
        public void Load_ShippedNameInFile_Ignored()
        {
            var r = PresetStore.Load("breast\tStandard\tsoftness=0.9\n");
            Assert.True(r.TryBreast("Standard", out var st));
            Assert.Equal(0.5f, st.Softness, 5);
            Assert.Equal(4, r.BreastNames.Count);
        }

        [Fact]
        public void CleanName_RemovesTabsAndNewlines_Trims()
        {
            Assert.Equal("a b", PresetStore.CleanName(" a\tb\n "));
            Assert.Equal("", PresetStore.CleanName("  \t "));
            Assert.Equal("", PresetStore.CleanName(null));
            var s = new PresetStore();
            Assert.False(s.SetBreast(" \t", BreastShape.Standard));
            Assert.True(s.SetBreast("x\ty", BreastShape.Standard));
            Assert.True(s.TryBreast("x y", out _));
        }

        [Fact]
        public void Delete_User_Works_Shipped_Refused()
        {
            var s = new PresetStore();
            s.SetBreast("Mine", BreastShape.Standard);
            Assert.True(s.Delete("Mine", garment: false));
            Assert.False(s.TryBreast("Mine", out _));
            Assert.False(s.Delete("Soft", garment: false));
            Assert.False(s.Delete("Bra", garment: true));
            Assert.True(s.TryGarment("Bra", out _));
        }

        [Fact]
        public void Names_ShippedFirstThenUserSorted()
        {
            var s = new PresetStore();
            s.SetBreast("zeta", BreastShape.Standard);
            s.SetBreast("Alpha", BreastShape.Standard);
            Assert.Equal(new[] { "Standard", "Defined", "Soft", "Off", "Alpha", "zeta" }, s.BreastNames.ToArray());
        }

        [Fact]
        public void Unicode_NameRoundTrips()
        {
            var s = new PresetStore();
            var b = BreastShape.Standard; b.Softness = 0.95f;
            s.SetBreast("ふわふわ", b);
            var r = PresetStore.Load(s.Save());
            Assert.True(r.TryBreast("ふわふわ", out var rb));
            Assert.Equal(0.95f, rb.Softness, 5);
        }
    }
}
