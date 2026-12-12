using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class LegPressTests
    {
        [Fact] public void OwnLeg_NeverPressesOwnThigh() => Assert.False(LegPress.Presses(true, 0, 0, true));
        [Fact] public void OwnOtherLeg_PressesWhenOn() => Assert.True(LegPress.Presses(true, 0, 1, true));
        [Fact] public void OwnOtherLeg_NotWhenOff() => Assert.False(LegPress.Presses(true, 0, 1, false));
        [Fact] public void OtherCharactersLeg_AlwaysPresses() => Assert.True(LegPress.Presses(false, 0, 0, false));
    }
}
