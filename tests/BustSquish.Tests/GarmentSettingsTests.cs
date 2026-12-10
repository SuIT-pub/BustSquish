using System.Globalization;
using System.Threading;
using BustSquish.Clothing;
using Xunit;

namespace BustSquish.Tests
{
    public class GarmentSettingsTests
    {
        [Fact]
        public void Preset_SaveLoad_RoundTrips()
        {
            var s = new GarmentSettings();
            s.Set(2, "mat.BraFix/1204", new GarmentSetting { Stiffness = 0f, GapMm = 1.5f, Name = "Micro", Preset = "Bikini" });
            var r = GarmentSettings.Load(s.Save());
            Assert.Equal("Bikini", r.Get(2, "mat.BraFix/1204").Preset);
            Assert.Equal("Micro", r.Get(2, "mat.BraFix/1204").Name);
        }

        [Fact]
        public void OldFile_SevenColumns_PresetEmpty()
        {
            var r = GarmentSettings.Load("2\tmat.BraFix/1204\t0\t1.5\t0\tMicro\t0.2\n");
            var g = r.Get(2, "mat.BraFix/1204");
            Assert.Equal("", g.Preset ?? "");
            Assert.Equal(0.2f, g.Hold, 5);
        }

        [Fact]
        public void OldFile_FiveColumns_StillLoads()
        {
            var r = GarmentSettings.Load("0\t100034322\t0.1\t2\t0\n");
            Assert.True(r.Has(0, "100034322"));
            Assert.Equal("", r.Get(0, "100034322").Preset ?? "");
        }

        [Fact]
        public void Unknown_GivesSlotDefault()
        {
            var s = new GarmentSettings();
            Assert.Equal(0.6f, s.Get(2, "77").Stiffness, 5);
            Assert.Equal(1.5f, s.Get(2, "77").GapMm, 5);
            Assert.Equal(0.1f, s.Get(0, "77").Stiffness, 5);
            Assert.Equal(2f, s.Get(0, "77").GapMm, 5);
            Assert.False(s.Get(0, "77").Ignore);
            Assert.False(s.Has(0, "77"));
        }

        [Fact]
        public void SetGet_RoundTripsThroughText()
        {
            var old = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE"); // comma decimals must not leak into the file
            try
            {
                var s = new GarmentSettings();
                s.Set(2, "1234", new GarmentSetting { Stiffness = 0.25f, GapMm = 3.5f, Ignore = true, Name = "Micro bikini top" });
                s.Set(0, "-5", new GarmentSetting { Stiffness = 1f, GapMm = 0f, Ignore = false, Name = "Sweater" });
                var back = GarmentSettings.Load(s.Save());
                var a = back.Get(2, "1234");
                Assert.Equal(0.25f, a.Stiffness, 5); Assert.Equal(3.5f, a.GapMm, 5); Assert.True(a.Ignore); Assert.Equal("Micro bikini top", a.Name);
                Assert.Equal(1f, back.Get(0, "-5").Stiffness, 5);
                Assert.True(back.Has(0, "-5"));
            }
            finally { Thread.CurrentThread.CurrentCulture = old; }
        }

        [Fact]
        public void Hold_DefaultsToZero_AndRoundTrips()
        {
            var s = new GarmentSettings();
            Assert.Equal(0f, s.Get(0, "1").Hold, 5);
            Assert.Equal(0f, s.Get(2, "1").Hold, 5);
            s.Set(0, "7", new GarmentSetting { Stiffness = 0.1f, GapMm = 2f, Hold = 0.75f, Name = "Push-up top" });
            var back = GarmentSettings.Load(s.Save());
            Assert.Equal(0.75f, back.Get(0, "7").Hold, 5);
            Assert.Equal("Push-up top", back.Get(0, "7").Name);
        }

        [Fact]
        public void Load_OldLineWithoutHold_HoldsNothing()
        {
            var s = GarmentSettings.Load("0\t3\t0.5\t1\t0\told file\n");
            Assert.Equal(0f, s.Get(0, "3").Hold, 5);
            Assert.Equal("old file", s.Get(0, "3").Name);
        }

        [Fact]
        public void Reset_BackToDefault()
        {
            var s = new GarmentSettings();
            s.Set(2, "9", new GarmentSetting { Stiffness = 0f, GapMm = 9f, Name = "x" });
            s.Reset(2, "9");
            Assert.False(s.Has(2, "9"));
            Assert.Equal(0.6f, s.Get(2, "9").Stiffness, 5);
        }

        [Fact]
        public void ModKey_RoundTripsThroughText()
        {
            var s = new GarmentSettings();
            s.Set(0, "com.someone.tops/12", new GarmentSetting { Stiffness = 0.3f, GapMm = 2f, Hold = 1f, Name = "Push-up top" });
            var back = GarmentSettings.Load(s.Save());
            Assert.True(back.Has(0, "com.someone.tops/12"));
            Assert.Equal(1f, back.Get(0, "com.someone.tops/12").Hold, 5);
        }

        [Fact]
        public void Adopt_MovesAnOldNumberedEntryToTheModKey()
        {
            // Saved before keys: the local id the game gave the mod item then.
            var s = GarmentSettings.Load("0\t100034322\t0.3\t2\t0\tTurtle neck\t0.5\n");
            Assert.True(s.Adopt(0, 100034322, "com.someone.tops/12", "Turtle neck"));
            Assert.False(s.Has(0, "100034322"));
            Assert.Equal(0.5f, s.Get(0, "com.someone.tops/12").Hold, 5);
            Assert.False(s.Adopt(0, 100034322, "com.someone.tops/12", "Turtle neck")); // once
        }

        [Fact]
        public void Adopt_NotWhenTheNumberNowBelongsToAnotherGarment()
        {
            // The game numbers mod items anew as mods come and go: the old number may be another garment's today.
            var s = GarmentSettings.Load("0\t100034322\t0.3\t2\t0\tTurtle neck\t0.5\n");
            Assert.False(s.Adopt(0, 100034322, "com.other/3", "Wrap shirt"));
            Assert.True(s.Has(0, "100034322"));
            Assert.False(s.Has(0, "com.other/3"));
        }

        [Fact]
        public void Adopt_KeepsAnEntryAlreadyUnderTheKey()
        {
            var s = new GarmentSettings();
            s.Set(0, "100034322", new GarmentSetting { Stiffness = 0.9f, Name = "old" });
            s.Set(0, "com.someone.tops/12", new GarmentSetting { Stiffness = 0.2f, Name = "new" });
            Assert.False(s.Adopt(0, 100034322, "com.someone.tops/12", "Turtle neck"));
            Assert.Equal(0.2f, s.Get(0, "com.someone.tops/12").Stiffness, 5);
            Assert.True(s.Has(0, "100034322")); // left for whatever item has that number now
        }

        [Fact]
        public void Adopt_GameItemKeyIsItsNumber_NothingToDo()
        {
            var s = new GarmentSettings();
            s.Set(1, "5", new GarmentSetting { Stiffness = 0.4f, Name = "skirt" });
            Assert.False(s.Adopt(1, 5, "5", "skirt"));
            Assert.True(s.Has(1, "5"));
        }

        [Fact]
        public void Load_IgnoresBadLines()
        {
            var s = GarmentSettings.Load("# comment\nnonsense\nx\t5\t0.5\t1\t0\tbad slot\n2\t\t0.5\t1\t0\tno key\n2\t6\tsoft\t1\t0\tbad number\n0\t3\t0.5\t1\t0\tgood\n");
            Assert.False(s.Has(2, "6"));
            Assert.False(s.Has(2, ""));
            Assert.True(s.Has(0, "3"));
            Assert.Equal(0.5f, s.Get(0, "3").Stiffness, 5);
        }
    }
}
