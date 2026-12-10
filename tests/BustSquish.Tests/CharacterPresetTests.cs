using System.Collections.Generic;
using BustSquish.Presets;
using Xunit;

namespace BustSquish.Tests
{
    public class CharacterPresetTests
    {
        [Fact]
        public void EffectiveOn_PresetWins_ElseSwitch()
        {
            var store = new PresetStore();
            var c = new CharacterPreset();
            Assert.False(c.EffectiveOn(false));
            c.Apply("Off", store);
            Assert.False(c.EffectiveOn(true)); // saved as enabled=false, so older versions see it off too
        }

        [Fact]
        public void ClearKeepingOn_SwitchSurvivesGoingBackToGlobal()
        {
            var store = new PresetStore();
            var c = new CharacterPreset();
            bool enabled = false;          // switched off without a preset
            c.Apply("Standard", store);    // on
            c.ClearKeepingOn(ref enabled); // back to global settings: stays on, as shown
            Assert.True(enabled);
            Assert.False(c.Has);
            c.Apply("Off", store);
            c.ClearKeepingOn(ref enabled);
            Assert.False(enabled);
        }

        [Fact]
        public void ApplyForNew_CardSavedOff_StaysOff()
        {
            var store = new PresetStore();
            var c = new CharacterPreset();
            Assert.True(c.ApplyForNew("Defined", store, cardOn: false));
            Assert.Equal("Defined", c.Name);
            Assert.False(c.Shape.On);
            var d = new CharacterPreset();
            d.ApplyForNew("Defined", store, cardOn: true);
            Assert.True(d.Shape.On);
            Assert.False(new CharacterPreset().ApplyForNew("Nope", store, true));
        }

        [Theory]
        [InlineData(100, 100, false, true)]  // SceneLoad in the reload's frame
        [InlineData(100, 98, false, true)]   // just before
        [InlineData(100, 104, false, true)]  // raised after the reload (other order)
        [InlineData(100, 50, false, false)]  // an older load: added by the user
        [InlineData(100, -100, false, false)]// no load at all
        [InlineData(100, -100, true, true)]  // reloaded while KKAPI says a load runs
        public void CameWithScene_LoadNearTheReload(int reloadFrame, int loadFrame, bool loading, bool expected)
        {
            Assert.Equal(expected, CharacterPreset.CameWithScene(reloadFrame, loadFrame, loading));
        }

        [Fact]
        public void NoData_NoPreset()
        {
            var c = new CharacterPreset();
            c.Read(null);
            Assert.False(c.Has);
            c.Read(new Dictionary<string, object> { ["enabled"] = false, ["handGapL"] = 3f });
            Assert.False(c.Has);
        }

        [Fact]
        public void Apply_CopiesValues()
        {
            var store = new PresetStore();
            var c = new CharacterPreset();
            Assert.True(c.Apply("Defined", store));
            Assert.True(c.Has);
            Assert.Equal("Defined", c.Name);
            Assert.Equal(0.085f, c.Shape.Softness, 5);
            Assert.False(c.Apply("Nope", store));
            Assert.Equal("Defined", c.Name);
        }

        [Fact]
        public void Changed_AfterSliderMove_TrueAfterApplyAgain_False()
        {
            var store = new PresetStore();
            var c = new CharacterPreset();
            c.Apply("Soft", store);
            Assert.False(c.Changed(store));
            var s = c.Shape; s.GiveWay = 0.3f; c.Shape = s;
            Assert.True(c.Changed(store));
            c.Apply(c.Name!, store);
            Assert.False(c.Changed(store));
        }

        [Fact]
        public void UnknownName_KeepsValues_NotChanged()
        {
            var d = new Dictionary<string, object>();
            var s = BreastShape.Standard; s.Softness = 0.2f;
            var src = new CharacterPreset { Name = "Friend's look", Shape = s };
            src.Write(d);
            var c = new CharacterPreset();
            c.Read(d);
            Assert.True(c.Has);
            Assert.Equal("Friend's look", c.Name);
            Assert.Equal(0.2f, c.Shape.Softness, 5);
            Assert.False(c.Changed(new PresetStore()));
        }

        [Fact]
        public void DeletedPreset_CharacterKeepsValues()
        {
            var store = new PresetStore();
            var mine = BreastShape.Standard; mine.Grip = 0.9f;
            store.SetBreast("Mine", mine);
            var c = new CharacterPreset();
            c.Apply("Mine", store);
            store.Delete("Mine", garment: false);
            Assert.True(c.Has);
            Assert.Equal("Mine", c.Name);
            Assert.Equal(0.9f, c.Shape.Grip, 5);
            Assert.False(c.Changed(store));
        }

        [Fact]
        public void WriteRead_RoundTrips()
        {
            var store = new PresetStore();
            var c = new CharacterPreset();
            c.Apply("Off", store);
            var d = new Dictionary<string, object>();
            c.Write(d);
            var r = new CharacterPreset();
            r.Read(d);
            Assert.Equal("Off", r.Name);
            Assert.False(r.Shape.On);
            Assert.True(c.Shape.SameAs(r.Shape));
            r.Clear();
            Assert.False(r.Has);
        }
    }
}
