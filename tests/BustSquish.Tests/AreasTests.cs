using BustSquish.Clothing;
using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class AreasTests
    {
        [Theory]
        [InlineData(0, AreaMask.Breasts)]
        [InlineData(2, AreaMask.Breasts)]
        [InlineData(1, AreaMask.Butt | AreaMask.Thighs)]
        [InlineData(3, AreaMask.Butt | AreaMask.Thighs)]
        [InlineData(5, AreaMask.Butt | AreaMask.Thighs)]
        [InlineData(6, AreaMask.Butt | AreaMask.Thighs)]
        [InlineData(4, AreaMask.None)]
        [InlineData(7, AreaMask.None)]
        public void DefaultFor_Slot(int slot, AreaMask expected) => Assert.Equal(expected, Areas.DefaultFor(slot));

        [Fact]
        public void Of_Kind() 
        {
            Assert.Equal(AreaMask.Breasts, Areas.Of(AreaKind.Breasts));
            Assert.Equal(AreaMask.Butt, Areas.Of(AreaKind.Butt));
            Assert.Equal(AreaMask.Thighs, Areas.Of(AreaKind.Thighs));
        }

        [Fact]
        public void AreasOf_AddsOverride()
        {
            var s = new GarmentSettings();
            s.Set(0, "swim", new GarmentSetting { Stiffness = 0.1f, GapMm = 2f, AddAreas = AreaMask.Butt });
            Assert.Equal(AreaMask.Breasts | AreaMask.Butt, s.AreasOf(0, "swim"));
            Assert.Equal(AreaMask.Butt | AreaMask.Thighs, s.AreasOf(5, "none saved"));
        }

        [Fact]
        public void AddAreas_SaveLoad_RoundTrips()
        {
            var s = new GarmentSettings();
            s.Set(0, "swim", new GarmentSetting { Stiffness = 0.1f, GapMm = 2f, Name = "Suit", Preset = "Top", AddAreas = AreaMask.Butt | AreaMask.Thighs });
            var g = GarmentSettings.Load(s.Save()).Get(0, "swim");
            Assert.Equal(AreaMask.Butt | AreaMask.Thighs, g.AddAreas);
            Assert.Equal("Suit", g.Name);
            Assert.Equal("Top", g.Preset);
        }

        [Fact]
        public void OldFile_EightColumns_NoAddedAreas()
        {
            var g = GarmentSettings.Load("0\tswim\t0.1\t2\t0\tSuit\t0.3\tTop\n").Get(0, "swim");
            Assert.Equal(AreaMask.None, g.AddAreas);
            Assert.Equal(0.3f, g.Hold, 5);
            Assert.Equal("Top", g.Preset);
            Assert.Equal(2f, g.GapMm, 5);
        }
    }
}
