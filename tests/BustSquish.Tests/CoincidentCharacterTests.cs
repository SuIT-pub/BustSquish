using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class CoincidentCharacterTests
    {
        [Fact]
        public void DuplicateInSamePlace_IsCoincident()
        {
            var hips = new Vector3(0.1f, 9.5f, 0.2f);
            Assert.True(ColliderFilter.Coincident(hips, hips + new Vector3(0.05f, 0, 0)));
        }

        [Fact]
        public void PartnerPressingChestToChest_IsNotCoincident()
        {
            // Chest to chest the hips are ~25 cm apart; sitting on a lap ~20 cm.
            var hips = new Vector3(0f, 9.5f, 0f);
            Assert.False(ColliderFilter.Coincident(hips, hips + new Vector3(0, 0, 2.0f)));
            Assert.False(ColliderFilter.Coincident(hips, hips + new Vector3(0, 0.5f, 1.2f)));
        }
    }
}
