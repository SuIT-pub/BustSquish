using BustSquish.Clothing;
using Xunit;

namespace BustSquish.Tests
{
    public class BoneChoiceTests
    {
        [Fact]
        public void Kept_WhenItsBonesDrawTheGarment() => Assert.True(BoneChoices.Keep(0.0001f));

        [Fact]
        public void Kept_WhileItsBoneCopiesLagInAnAnimation() => Assert.True(BoneChoices.Keep(0.33f)); // copies updated after us, 33 mm behind

        [Fact]
        public void Skipped_WhenAnotherPluginDrawsItFarAway() => Assert.False(BoneChoices.Keep(4.8f)); // a skirt drawn 480 mm off
    }
}
