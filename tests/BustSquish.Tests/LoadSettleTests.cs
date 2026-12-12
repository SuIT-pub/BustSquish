using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class LoadSettleTests
    {
        [Fact]
        public void WaitsAfterASceneLoad()
        {
            Assert.True(LoadSettle.Waiting(now: 100f + LoadSettle.Seconds - 0.1f, sceneLoaded: 100f, reloaded: -1000f, loading: false));
            Assert.False(LoadSettle.Waiting(now: 100f + LoadSettle.Seconds + 0.1f, sceneLoaded: 100f, reloaded: -1000f, loading: false));
        }

        [Fact]
        public void WaitsAfterTheCharacterWasReloaded()
        {
            Assert.True(LoadSettle.Waiting(now: 50f + LoadSettle.Seconds - 0.1f, sceneLoaded: -1000f, reloaded: 50f, loading: false));
            Assert.False(LoadSettle.Waiting(now: 50f + LoadSettle.Seconds + 0.1f, sceneLoaded: -1000f, reloaded: 50f, loading: false));
        }

        [Fact]
        public void WaitsWhileALoadIsInProgress()
        {
            Assert.True(LoadSettle.Waiting(now: 1000f, sceneLoaded: -1000f, reloaded: -1000f, loading: true));
        }
    }
}
