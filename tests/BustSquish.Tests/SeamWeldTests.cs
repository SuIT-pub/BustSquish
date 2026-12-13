using BustSquish.Clothing;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class SeamWeldTests
    {
        [Fact]
        public void Groups_JoinVerticesAtTheSamePlaceOnly()
        {
            var pos = new[] { new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0.0000001f), new Vector3(2f, 0f, 0f) };
            var g = SeamWeld.Groups(pos);
            Assert.Equal(2, g.Length);
            Assert.Equal(new[] { 0, 2 }, g[0]);
            Assert.Equal(new[] { 1, 3 }, g[1]);
        }

        [Fact]
        public void Average_GivesEachSeamOneOffset()
        {
            // A seam's two vertices were lifted by different triangles: 4 mm and 0 mm. Apart they open the seam.
            var off = new[] { new Vector3(0f, 0f, 0.04f), new Vector3(1f, 1f, 1f), new Vector3(0f, 0f, 0f) };
            SeamWeld.Average(new[] { new[] { 0, 2 } }, off);
            Assert.Equal(0.02f, off[0].z, 6);
            Assert.Equal(0.02f, off[2].z, 6);
            Assert.Equal(new Vector3(1f, 1f, 1f), off[1]);
        }
    }
}
