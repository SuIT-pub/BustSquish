using BustSquish.Core;
using Xunit;

namespace BustSquish.Tests
{
    public class HaloOwnersTests
    {
        [Fact]
        public void CoreAlwaysWritable_HaloOfAnotherCoreNot()
        {
            // Section 0: core {1,2}, halo {3}; section 1: core {3,4}, halo {2}.
            var w = HaloOwners.Writable(new[] { new[] { 1, 2, 3 }, new[] { 3, 4, 2 } }, new[] { 2, 2 });
            Assert.Equal(new[] { 0, 1 }, w[0]);
            Assert.Equal(new[] { 0, 1 }, w[1]);
        }

        [Fact]
        public void HaloInNoCore_WrittenByTheFirstSectionOnly()
        {
            // Vertex 9 lies in both halos and in no core: one section writes it, the first.
            var w = HaloOwners.Writable(new[] { new[] { 1, 9 }, new[] { 2, 9 } }, new[] { 1, 1 });
            Assert.Equal(new[] { 0, 1 }, w[0]);
            Assert.Equal(new[] { 0 }, w[1]);
        }
    }
}
