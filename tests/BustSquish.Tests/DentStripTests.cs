using BustSquish.Core;
using UnityEngine;
using Xunit;

namespace BustSquish.Tests
{
    public class DentStripTests
    {
        [Fact]
        public void CopyOfDentedMesh_RegionBackToRest()
        {
            var rest = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(2, 0, 0) };
            var written = new[] { new Vector3(0, 0, -0.1f), new Vector3(1, 0, -0.2f), new Vector3(2, 0, 0) };
            var copy = (Vector3[])written.Clone();
            int n = DentStrip.Strip(copy, written, rest, new[] { 0, 1, 2 });
            Assert.Equal(2, n);
            Assert.Equal(rest, copy);
        }

        [Fact]
        public void VertexChangedByAnotherPlugin_IsKept()
        {
            var rest = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0) };
            var written = new[] { new Vector3(0, 0, -0.1f), new Vector3(1, 0, -0.2f) };
            var copy = new[] { new Vector3(0, 0, -0.1f), new Vector3(1, 0.5f, -0.2f) }; // vertex 1 edited by someone else
            DentStrip.Strip(copy, written, rest, new[] { 0, 1 });
            Assert.Equal(rest[0], copy[0]);
            Assert.Equal(new Vector3(1, 0.5f, -0.2f), copy[1]);
        }

        [Fact]
        public void OutsideRegion_Untouched()
        {
            var rest = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0) };
            var written = new[] { new Vector3(0, 0, -0.1f), new Vector3(1, 0, -0.3f) };
            var copy = (Vector3[])written.Clone();
            DentStrip.Strip(copy, written, rest, new[] { 0 });
            Assert.Equal(new Vector3(1, 0, -0.3f), copy[1]);
        }
    }
}
