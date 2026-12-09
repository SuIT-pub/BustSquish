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

        [Fact]
        public void NewShape_AnotherPluginWroteADifferentShape()
        {
            // HS2ClothesFit writes the body fitted to the new outfit into the mesh we write in place.
            var rest = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0) };
            var written = new[] { new Vector3(0, 0, -0.1f), new Vector3(1, 0, 0) };
            var now = new System.Collections.Generic.List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0.3f, 0) };
            Assert.True(DentStrip.NewShape(now, written, rest));
        }

        [Fact]
        public void NewShape_NotWhenOurRestOrOurDentIsThere()
        {
            // Someone wrote our rest shape again (re-applying the data we took over), or nothing happened.
            var rest = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0) };
            var written = new[] { new Vector3(0, 0, -0.1f), new Vector3(1, 0, 0) };
            Assert.False(DentStrip.NewShape(new System.Collections.Generic.List<Vector3>(rest), written, rest));
            Assert.False(DentStrip.NewShape(new System.Collections.Generic.List<Vector3>(written), written, rest));
        }

        [Fact]
        public void NewShape_VertexCountChanged()
        {
            var rest = new[] { new Vector3(0, 0, 0) };
            Assert.True(DentStrip.NewShape(new System.Collections.Generic.List<Vector3> { Vector3.zero, Vector3.one }, rest, rest));
        }
    }
}
