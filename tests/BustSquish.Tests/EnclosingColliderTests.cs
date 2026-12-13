using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class EnclosingColliderTests
    {
        // A body area in world units (10 units = 1 m): about 30 cm across, like a butt or a breast.
        private static readonly Box3 Area = new Box3(new Vector3(-0.15f, 0.8f, -0.15f), new Vector3(0.15f, 1.1f, 0.15f));

        // A skybox sphere (radius 4500, centre ~250 units away, as in a user's scene): the area lies wholly inside it.
        // It presses nothing, it is a backdrop; taken as solid it pushes every skin point outward by Max depth.
        [Fact]
        public void SkyboxSphere_AroundTheArea_Encloses()
        {
            var sky = new SphereShape(new Vector3(247.6f, 8.4f, -12.9f), 4500f);
            Assert.True(ColliderFilter.Encloses(sky, Area));
        }

        // A room-sized box the character stands in encloses the area too.
        [Fact]
        public void RoomBox_AroundTheArea_Encloses()
        {
            var room = new BoxShape(Vector3.zero, Vector3.right, Vector3.up, Vector3.forward, new Vector3(30f, 30f, 30f));
            Assert.True(ColliderFilter.Encloses(room, Area));
        }

        // A ball pressing into the area covers only part of it: it still dents.
        [Fact]
        public void BallPressingIn_DoesNotEnclose()
        {
            var ball = new SphereShape(new Vector3(0f, 0.95f, 0.25f), 0.15f);
            Assert.False(ColliderFilter.Encloses(ball, Area));
        }

        // A floor box under the feet, reaching up to mid-area: not every corner is inside, so it still counts.
        [Fact]
        public void FloorReachingIntoTheArea_DoesNotEnclose()
        {
            var floor = new BoxShape(new Vector3(0f, -9.05f, 0f), Vector3.right, Vector3.up, Vector3.forward, new Vector3(30f, 10f, 30f));
            Assert.False(ColliderFilter.Encloses(floor, Area));
        }
    }
}
