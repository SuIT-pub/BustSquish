using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class NearestMapTests
    {
        [Fact]
        public void EachPoint_MapsToNearestTarget()
        {
            var targets = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) };
            var points = new[] { new Vector3(0.9f, 0.1f, 0), new Vector3(0.1f, 0.8f, 0.2f), new Vector3(-1, -1, 0) };
            var map = new int[3];
            NearestMap.Build(points, targets, map);
            Assert.Equal(new[] { 1, 2, 0 }, map);
        }

        [Fact]
        public void Apply_CopiesOffsetOfMappedTarget()
        {
            var offsets = new[] { new Vector3(0, 0, -1), new Vector3(0, 0, -2) };
            var map = new[] { 1, 1, 0 };
            var into = new Vector3[3];
            NearestMap.Apply(map, offsets, into);
            Assert.Equal(new Vector3(0, 0, -2), into[0]);
            Assert.Equal(new Vector3(0, 0, -1), into[2]);
        }
    }
}
