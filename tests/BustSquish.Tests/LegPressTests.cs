using UnityEngine;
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

        [Fact]
        public void Near_ParallelLegsApart_No()
            => Assert.False(LegPress.Near(new Vector3(0, 0, 0), new Vector3(0, 5, 0), 0.6f, new Vector3(2, 0, 0), new Vector3(2, 5, 0), 0.6f, 0.1f));

        [Fact]
        public void Near_ThighsTouching_Yes()
            => Assert.True(LegPress.Near(new Vector3(0, 0, 0), new Vector3(0, 5, 0), 0.6f, new Vector3(1.25f, 0, 0), new Vector3(1.25f, 5, 0), 0.6f, 0.1f));

        [Fact]
        public void Near_CrossedOverEndToSide_Yes()
            => Assert.True(LegPress.Near(new Vector3(0, 0, 0), new Vector3(0, 5, 0), 0.6f, new Vector3(-3, 2, 1), new Vector3(3, 2, 1), 0.4f, 0.1f));

        [Fact]
        public void Near_CrossedButAbove_No()
            => Assert.False(LegPress.Near(new Vector3(0, 0, 0), new Vector3(0, 5, 0), 0.6f, new Vector3(-3, 2, 1.2f), new Vector3(3, 2, 1.2f), 0.4f, 0.1f));
    }
}
