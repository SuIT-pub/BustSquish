using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class BreastCalmTests
    {
        private static float[] At(float x) => new[] { x, 0f, 0f, 0f, x, 0f };

        [Fact]
        public void BonesThatDoNotMoveBecomeStillAfterSomeTicks()
        {
            var calm = new BreastCalm();
            for (int i = 0; i < BreastCalm.StillTicks; i++) { calm.Update(At(1f)); Assert.False(calm.Still); }
            calm.Update(At(1f));
            Assert.True(calm.Still);
        }

        [Fact]
        public void ABoneMovingMoreThanTheThresholdStartsOver()
        {
            var calm = new BreastCalm();
            for (int i = 0; i < BreastCalm.StillTicks + 1; i++) calm.Update(At(1f));
            Assert.True(calm.Still);
            calm.Update(At(1f + BreastCalm.StillMm * 2f));
            Assert.False(calm.Still);
        }

        [Fact]
        public void TinyJitterBelowTheThresholdCountsAsStill()
        {
            var calm = new BreastCalm();
            for (int i = 0; i < BreastCalm.StillTicks + 1; i++) calm.Update(At(1f + (i % 2) * BreastCalm.StillMm * 0.5f));
            Assert.True(calm.Still);
        }

        [Fact]
        public void BindsOnlyWhenStillOrAfterWaitingLongEnough()
        {
            Assert.False(BreastCalm.MayBind(still: false, pendingTicks: BreastCalm.MaxWaitTicks - 1));
            Assert.True(BreastCalm.MayBind(still: true, pendingTicks: 0));
            Assert.True(BreastCalm.MayBind(still: false, pendingTicks: BreastCalm.MaxWaitTicks));
        }
    }
}
