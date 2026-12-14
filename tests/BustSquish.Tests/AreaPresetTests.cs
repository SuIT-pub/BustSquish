using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using BustSquish.Core;
using BustSquish.Presets;
using Xunit;

namespace BustSquish.Tests
{
    public class AreaPresetTests
    {
        [Fact]
        public void ButtAndThighs_ShipStandard_WithTheirDefaults()
        {
            var s = new PresetStore();
            Assert.Equal(new[] { "Standard" }, s.Names(AreaKind.Butt).ToArray());
            Assert.Equal(new[] { "Standard" }, s.Names(AreaKind.Thighs).ToArray());
            Assert.True(s.TryArea(AreaKind.Butt, "Standard", out var b));
            Assert.Equal(0.35f, b.Softness, 5);
            Assert.Equal(80f, b.MaxDepthMm, 5);
            Assert.Equal(0.3f, b.GiveWay, 5);
            Assert.True(s.TryArea(AreaKind.Thighs, "Standard", out var t));
            Assert.Equal(1f, t.Softness, 5);
            Assert.Equal(35f, t.MaxDepthMm, 5);
            Assert.False(s.TryArea(AreaKind.Butt, "Soft", out _)); // a breast preset, not a butt one
            Assert.True(s.IsShipped(AreaKind.Butt, "Standard"));
            Assert.False(s.SetArea(AreaKind.Thighs, "Standard", BreastShape.StandardFor(AreaKind.Thighs)));
        }

        [Fact]
        public void AreaPresets_AreSeparateLists()
        {
            var s = new PresetStore();
            var b = BreastShape.StandardFor(AreaKind.Butt); b.Softness = 0.9f;
            Assert.True(s.SetArea(AreaKind.Butt, "Mine", b));
            Assert.False(s.TryArea(AreaKind.Thighs, "Mine", out _));
            Assert.False(s.TryBreast("Mine", out _));
            Assert.Equal(new[] { "Standard", "Mine" }, s.Names(AreaKind.Butt).ToArray());
            Assert.False(s.Delete(AreaKind.Thighs, "Mine"));
            Assert.True(s.Delete(AreaKind.Butt, "Mine"));
            Assert.Equal(new[] { "Standard" }, s.Names(AreaKind.Butt).ToArray());
        }

        [Fact]
        public void SaveLoad_AreaPresets_RoundTrip_OnlyTheirValues()
        {
            var old = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                var s = new PresetStore();
                var b = BreastShape.StandardFor(AreaKind.Butt); b.Softness = 0.25f; b.GiveWay = 0.75f;
                var t = BreastShape.StandardFor(AreaKind.Thighs); t.MaxDepthMm = 50f; t.ReleaseSpeed = 3f;
                s.SetArea(AreaKind.Butt, "Firm butt", b);
                s.SetArea(AreaKind.Thighs, "Deep", t);
                string text = s.Save();
                Assert.Contains("butt\tFirm butt\t", text);
                string thighLine = text.Split('\n').Single(l => l.StartsWith("thigh\t"));
                Assert.DoesNotContain("giveWay", thighLine);
                Assert.DoesNotContain("on=", thighLine);
                Assert.DoesNotContain("chestDentMm", thighLine);
                var r = PresetStore.Load(text);
                Assert.True(r.TryArea(AreaKind.Butt, "Firm butt", out var rb));
                Assert.True(b.SameAs(rb, AreaKind.Butt));
                Assert.True(r.TryArea(AreaKind.Thighs, "Deep", out var rt));
                Assert.True(t.SameAs(rt, AreaKind.Thighs));
            }
            finally { Thread.CurrentThread.CurrentCulture = old; }
        }

        [Fact]
        public void Load_ThighLine_MissingValues_AreThighDefaults()
        {
            var r = PresetStore.Load("thigh\tT\tsoftness=0.4\n");
            Assert.True(r.TryArea(AreaKind.Thighs, "T", out var t));
            Assert.Equal(0.4f, t.Softness, 5);
            Assert.Equal(35f, t.MaxDepthMm, 5); // the thighs' default, not the breasts' 120
        }

        [Fact]
        public void SameAs_ComparesOnlyTheAreasValues()
        {
            var a = BreastShape.StandardFor(AreaKind.Thighs);
            var b = a; b.GiveWay = 0.9f; b.Grip = 0.1f; b.On = false; // thighs use none of these
            Assert.True(a.SameAs(b, AreaKind.Thighs));
            Assert.False(a.SameAs(b, AreaKind.Butt));     // give way
            Assert.False(a.SameAs(b, AreaKind.Breasts));
            Assert.True(a.SameValues(a.WithOn(false), AreaKind.Breasts));
            Assert.False(a.SameAs(a.WithOn(false), AreaKind.Breasts));
        }

        [Fact]
        public void CharacterPreset_PerArea_KeysDoNotCollide()
        {
            var store = new PresetStore();
            var breast = new CharacterPreset();
            var butt = new CharacterPreset(AreaKind.Butt);
            var thigh = new CharacterPreset(AreaKind.Thighs);
            breast.Apply("Soft", store);
            butt.Apply("Standard", store);
            var bs = butt.Shape; bs.Softness = 0.6f; butt.Shape = bs;
            var d = new Dictionary<string, object>();
            breast.Write(d); butt.Write(d); thigh.Write(d); // thighs without a preset: nothing written
            Assert.Equal("Soft", d["preset"]);
            Assert.Equal("Standard", d["butt.preset"]);
            Assert.False(d.ContainsKey("thighs.preset"));
            Assert.False(d.ContainsKey("butt.on"));

            var rb = new CharacterPreset(); rb.Read(d);
            var ru = new CharacterPreset(AreaKind.Butt); ru.Read(d);
            var rt = new CharacterPreset(AreaKind.Thighs); rt.Read(d);
            Assert.Equal("Soft", rb.Name);
            Assert.Equal(0.8f, rb.Shape.Softness, 5);
            Assert.Equal("Standard", ru.Name);
            Assert.Equal(0.6f, ru.Shape.Softness, 5);
            Assert.True(ru.Changed(store));
            Assert.False(rt.Has);
            Assert.Equal(1f, rt.Shape.Softness, 5); // cleared to the thighs' standard
        }

        [Fact]
        public void CharacterPreset_OlderSceneWithBreastPresetOnly_ButtHasNone()
        {
            var d = new Dictionary<string, object> { ["preset"] = "Defined", ["softness"] = 0.085f };
            var butt = new CharacterPreset(AreaKind.Butt);
            butt.Read(d);
            Assert.False(butt.Has);
        }

        [Fact]
        public void CharacterPreset_ButtForNew_IgnoresCardOff()
        {
            var store = new PresetStore();
            var butt = new CharacterPreset(AreaKind.Butt);
            Assert.True(butt.ApplyForNew("Standard", store, cardOn: false));
            Assert.Equal("Standard", butt.Name);
            Assert.False(butt.Changed(store));
        }

        [Fact]
        public void Settings_SaveLoad_RoundTrip()
        {
            var s = new PresetStore();
            var v = new Dictionary<string, string>
            {
                ["General/Enabled"] = "true",
                ["Breasts/Softness"] = "0.3",
                ["General/Preset for new characters"] = "Defined",
                ["Bad key"] = "x",            // no section: left out
                ["A/b=c"] = "x",              // '=' in the key: left out
                ["Butt/Odd"] = "a\tb",        // tab in the value: a space
            };
            Assert.True(s.SetSettings("Evening", v));
            Assert.Equal(new[] { PresetStore.DefaultsName, "Evening" }, s.SettingsNames.ToArray());
            var r = PresetStore.Load(s.Save());
            Assert.True(r.TrySettings("Evening", out var rv));
            Assert.Equal(4, rv.Count);
            Assert.Equal("0.3", rv["Breasts/Softness"]);
            Assert.Equal("Defined", rv["General/Preset for new characters"]);
            Assert.Equal("a b", rv["Butt/Odd"]);
        }

        [Fact]
        public void Settings_DefaultsReserved_Delete()
        {
            var s = new PresetStore();
            Assert.False(s.SetSettings(PresetStore.DefaultsName, new Dictionary<string, string>()));
            Assert.False(s.TrySettings(PresetStore.DefaultsName, out _));
            Assert.False(s.DeleteSettings(PresetStore.DefaultsName));
            s.SetSettings("Mine", new Dictionary<string, string> { ["General/Enabled"] = "false" });
            Assert.True(s.DeleteSettings("Mine"));
            Assert.Equal(new[] { PresetStore.DefaultsName }, s.SettingsNames.ToArray());
        }

        [Fact]
        public void OldFile_StillLoads()
        {
            // A 0.3.2 file: breast and garment lines only.
            var r = PresetStore.Load("# BustSquish presets: kind (breast or garment) TAB name TAB key=value ...\n" +
                "breast\tMine\ton=1\tsoftness=0.25\tbulge=0.5\tskinMm=0\tmaxDepthMm=120\tchestDentMm=4\tgiveWay=0.8\tgrip=0.5\tpress=30\trelease=8\n" +
                "garment\tLace\tstiffness=0.4\tgapMm=2.5\thold=0.1\n");
            Assert.True(r.TryBreast("Mine", out var b));
            Assert.Equal(0.25f, b.Softness, 5);
            Assert.True(r.TryGarment("Lace", out _));
            Assert.Equal(new[] { "Standard" }, r.Names(AreaKind.Butt).ToArray());
        }
    }

    internal static class ShapeTestExtensions
    {
        public static BreastShape WithOn(this BreastShape s, bool on) { s.On = on; return s; }
    }
}
