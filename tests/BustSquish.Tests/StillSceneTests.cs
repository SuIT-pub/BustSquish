using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class StillSceneTests
    {
        [Fact]
        public void RestsOnceTheInputsStayedStillForRestAfter()
        {
            var s = new StillScene();
            float t = 0f;
            while (t < StillScene.RestAfter - 0.05f) { Assert.False(s.Update(false, 0.02f)); t += 0.02f; }
            for (int i = 0; i < 5; i++) s.Update(false, 0.02f);
            Assert.True(s.Update(false, 0.02f));
        }

        [Fact]
        public void AnInputChangeWakesItAndStartsTheWaitAgain()
        {
            var s = new StillScene();
            for (int i = 0; i < 200; i++) s.Update(false, 0.02f);
            Assert.False(s.Update(true, 0.02f));
            Assert.False(s.Update(false, 0.02f));
            for (int i = 0; i < 200; i++) s.Update(false, 0.02f);
            Assert.True(s.Update(false, 0.02f));
        }

        [Fact]
        public void WakeStartsTheWaitAgain()
        {
            var s = new StillScene();
            for (int i = 0; i < 200; i++) s.Update(false, 0.02f);
            s.Wake();
            Assert.False(s.Update(false, 0.02f));
        }

        [Fact]
        public void AFrameHitchCountsAtMostAFractionOfASecond()
        {
            var s = new StillScene();
            Assert.False(s.Update(false, 5f)); // a scene load stalls a frame for seconds: that is no still scene yet
        }
    }
}
