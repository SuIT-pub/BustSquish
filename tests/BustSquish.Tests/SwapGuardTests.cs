using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class SwapGuardTests
    {
        [Fact]
        public void ThreeSwapsIn10s_Allowed()
        {
            var g = new SwapGuard();
            Assert.True(g.OnSwap(0f));
            Assert.True(g.OnSwap(1f));
            Assert.True(g.OnSwap(2f));
        }

        [Fact]
        public void FourthSwapIn10s_StandsDown()
        {
            var g = new SwapGuard();
            g.OnSwap(0f); g.OnSwap(1f); g.OnSwap(2f);
            Assert.False(g.OnSwap(3f));
            Assert.False(g.OnSwap(30f)); // stays down once tripped
        }

        [Fact]
        public void SwapsSpreadOut_NeverStandDown()
        {
            var g = new SwapGuard();
            for (int i = 0; i < 20; i++) Assert.True(g.OnSwap(i * 4f), "swap " + i);
        }

        [Fact]
        public void Reset_ClearsTrippedState()
        {
            var g = new SwapGuard();
            for (int i = 0; i < 4; i++) g.OnSwap(i);
            g.Reset();
            Assert.True(g.OnSwap(5f));
        }

        [Fact]
        public void StoodDown_RearmsAfterQuietWindow()
        {
            var g = new SwapGuard();
            for (int i = 0; i < 4; i++) g.OnSwap(i);
            Assert.True(g.StoodDown);
            g.StillSwapping(5f);
            Assert.False(g.Rearm(14f));   // 9 s quiet
            Assert.True(g.StoodDown);
            Assert.True(g.Rearm(15.5f));  // over 10 s quiet
            Assert.False(g.StoodDown);
        }

        [Fact]
        public void Rearm_NotWhileNotStoodDown()
        {
            var g = new SwapGuard();
            Assert.False(g.Rearm(100f));
        }
    }
}
