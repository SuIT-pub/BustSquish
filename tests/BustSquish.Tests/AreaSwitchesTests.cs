using System.Collections.Generic;
using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class AreaSwitchesTests
    {
        [Fact]
        public void Load_NoData_AllOn() => Assert.Equal(AreaMask.Breasts | AreaMask.Butt | AreaMask.Thighs, AreaSwitches.Load(null));

        [Fact]
        public void Load_ButtOff()
            => Assert.Equal(AreaMask.Breasts | AreaMask.Thighs, AreaSwitches.Load(new Dictionary<string, object> { { "butt", false } }));

        [Fact]
        public void Load_BreastsOff()
            => Assert.Equal(AreaMask.Butt | AreaMask.Thighs, AreaSwitches.Load(new Dictionary<string, object> { { "breasts", false } }));

        [Fact]
        public void Save_WritesOnlyWhatIsOff()
        {
            var d = new Dictionary<string, object>();
            AreaSwitches.Save(AreaMask.Breasts, d);
            Assert.Equal(2, d.Count);
            Assert.Equal(false, d["butt"]);
            Assert.Equal(false, d["thighs"]);
        }

        [Fact]
        public void Save_AllOn_WritesNothing()
        {
            var d = new Dictionary<string, object>();
            AreaSwitches.Save(AreaMask.Breasts | AreaMask.Butt | AreaMask.Thighs, d);
            Assert.Empty(d);
        }

        [Fact]
        public void RoundTrip()
        {
            var d = new Dictionary<string, object>();
            AreaSwitches.Save(AreaMask.Breasts | AreaMask.Butt, d);
            Assert.Equal(AreaMask.Breasts | AreaMask.Butt, AreaSwitches.Load(d));
        }

        [Fact]
        public void FinerMesh_OnByDefault_SavedOnlyWhenOff()
        {
            Assert.True(AreaSwitches.LoadFiner(null));
            var d = new System.Collections.Generic.Dictionary<string, object>();
            AreaSwitches.SaveFiner(true, d);
            Assert.Empty(d);
            AreaSwitches.SaveFiner(false, d);
            Assert.False(AreaSwitches.LoadFiner(d));
        }
    }
}
