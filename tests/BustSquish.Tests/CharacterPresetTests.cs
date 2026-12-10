using System.Collections.Generic;
using BustSquish.Presets;
using Xunit;

namespace BustSquish.Tests
{
    public class CharacterPresetTests
    {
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
