using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class WeightUnionTests
    {
        [Fact]
        public void SharedBonesCountOnce()
        {
            Assert.Equal(4, WeightUnion.Count(new[] { 1, 2, 3, 4 }, new[] { .4f, .3f, .2f, .1f }, new[] { 4, 3, 2, 1 }, new[] { .4f, .3f, .2f, .1f }));
        }

        [Fact]
        public void ZeroWeightsDoNotCount()
        {
            Assert.Equal(3, WeightUnion.Count(new[] { 1, 2, 0, 0 }, new[] { .5f, .5f, 0f, 0f }, new[] { 2, 3, 0, 0 }, new[] { .5f, .5f, 0f, 0f }));
        }

        [Fact]
        public void FiveBonesExceedTheLimit()
        {
            int n = WeightUnion.Count(new[] { 1, 2, 3, 0 }, new[] { .4f, .3f, .3f, 0f }, new[] { 4, 5, 0, 0 }, new[] { .5f, .5f, 0f, 0f });
            Assert.Equal(5, n);
            Assert.False(WeightUnion.Fits(n));
        }
    }
}
