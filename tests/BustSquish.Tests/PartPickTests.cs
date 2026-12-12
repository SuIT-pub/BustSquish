using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class PartPickTests
    {
        private static readonly bool[] Counts = { false, true, false };   // bone 1 is the area's
        private static readonly bool[] Skirt = { false, false, true };    // bone 2 a skirt bone

        [Fact]
        public void AnyWeight_WhenNoMinimum() => Assert.True(PartPick.Picks(new[] { 0, 1, 0, 0 }, new[] { 0.99f, 0.01f, 0f, 0f }, 0, Counts, Skirt, 0f));

        [Fact]
        public void TraceWeight_BelowMinimum_NotPicked() => Assert.False(PartPick.Picks(new[] { 0, 1, 0, 0 }, new[] { 0.99f, 0.01f, 0f, 0f }, 0, Counts, Skirt, 0.03f));

        [Fact]
        public void Weight_AtMinimum_Picked() => Assert.True(PartPick.Picks(new[] { 0, 1, 0, 0 }, new[] { 0.9f, 0.1f, 0f, 0f }, 0, Counts, Skirt, 0.03f));

        [Fact]
        public void SkirtBone_NeverPicked() => Assert.False(PartPick.Picks(new[] { 1, 2, 0, 0 }, new[] { 0.8f, 0.2f, 0f, 0f }, 0, Counts, Skirt, 0f));

        [Fact]
        public void NoAreaBone_NotPicked() => Assert.False(PartPick.Picks(new[] { 0, 0, 0, 0 }, new[] { 1f, 0f, 0f, 0f }, 0, Counts, Skirt, 0f));
    }
}
