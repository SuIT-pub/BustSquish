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
        public void RestingFarFromWhereTheyWereBoundIsDrift()
        {
            Assert.True(BreastCalm.Drifted(At(0f), At(BreastCalm.DriftMm + 0.1f)));
            Assert.False(BreastCalm.Drifted(At(0f), At(BreastCalm.DriftMm - 0.1f)));
        }

        [Fact]
        public void BonesFrozenOffTheirRestAndStillDriftOnceTheyMoveBackAndRest()
        {
            // Off-screen characters: the breast physics does not run, the bones stay where the load left them, still.
            var calm = new BreastCalm();
            var frozen = At(390f);
            for (int i = 0; i < BreastCalm.StillTicks + 1; i++) calm.Update(frozen);
            Assert.True(calm.Still);
            var rest = At(4f);
            for (int i = 0; i < BreastCalm.StillTicks + 1; i++) calm.Update(rest);
            Assert.True(calm.Still && BreastCalm.Drifted(frozen, rest));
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
