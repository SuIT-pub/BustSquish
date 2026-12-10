using BustSquish.Clothing;
using Xunit;

namespace BustSquish.Tests
{
    public class StiffnessTests
    {
        [Fact]
        public void Zero_IsNude()
        {
            Assert.Equal(0.8f, Stiffness.GiveWay(0.8f, 0f), 5);
            Assert.Equal(1f, Stiffness.DentScale(0f), 5);
        }

        [Fact]
        public void One_AllGiveWay()
        {
            Assert.Equal(Stiffness.MaxGiveWay, Stiffness.GiveWay(0.8f, 1f), 5);
            Assert.Equal(0f, Stiffness.DentScale(1f), 5);
        }

        [Fact]
        public void Monotonic()
        {
            float g = 0f, d = 2f;
            for (int i = 0; i <= 10; i++)
            {
                float s = i / 10f;
                Assert.True(Stiffness.GiveWay(0.5f, s) >= g); g = Stiffness.GiveWay(0.5f, s);
                Assert.True(Stiffness.DentScale(s) <= d); d = Stiffness.DentScale(s);
            }
        }

        [Fact]
        public void Hold_KeepsTheBreastInPlace()
        {
            Assert.Equal(Stiffness.GiveWay(0.8f, 0.1f), Stiffness.GiveWay(0.8f, 0.1f, 0f), 5);
            Assert.Equal(0f, Stiffness.GiveWay(0.8f, 0.1f, 1f), 5);
            Assert.Equal(Stiffness.GiveWay(0.8f, 0.6f) * 0.5f, Stiffness.GiveWay(0.8f, 0.6f, 0.5f), 5);
            Assert.Equal(0f, Stiffness.GiveWay(0.8f, 0.6f, 2f), 5); // clamped
        }
    }
}
